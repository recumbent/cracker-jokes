module Program

// The Pulumi args API is built around implicit conversions to Input<_>, so passing a bare
// string or int is the intended F# usage here. Suppressed deliberately, so that any warning
// which does appear in this build is a real one.
#nowarn "3391"

open Pulumi
open Pulumi.FSharp
open Pulumi.Kubernetes.Core.V1
open Pulumi.Kubernetes.Types.Inputs.Core.V1
open Pulumi.Kubernetes.Types.Inputs.Apps.V1
open Pulumi.Kubernetes.Types.Inputs.Meta.V1
open Pulumi.Kubernetes.Types.Inputs.Networking.V1

let private appName = "cracker-jokes"

/// Always the same tag. The deployment pulls it fresh on every rollout, and the rollout is forced
/// by the revision annotation below rather than by the image reference changing.
let private imageName = "ghcr.io/recumbent/cracker-jokes:latest"

let private containerPort = 8080

/// The path the ALB health check, the pod probes and the app all agree on across this estate.
let private healthPath = "/alive"

/// Pre-existing GHCR credentials in the production namespace, created outside this program - which
/// is the reason this deploys there rather than into a namespace of its own. Secrets do not cross
/// namespaces, so a new namespace would need its own copy before the pod could pull anything.
let private pullSecretName = "ghcr-dockerconfig"

/// Identifies the pods. This is the one thing that cannot be changed later - spec.selector is
/// immutable once the Deployment exists - so it stays minimal.
let private appLabel = inputMap [ ("app", input appName) ]

let private commonLabels =
    [
        ("app", input appName)
        ("app.kubernetes.io/name", input appName)
        ("app.kubernetes.io/managed-by", input "pulumi")
    ]

/// Everything goes through here, so nothing is created unlabelled or outside the namespace.
let private objectMeta (namespaceName: Input<string>) name =
    new ObjectMetaArgs(Name = input name, Namespace = namespaceName, Labels = inputMap commonLabels)

let private httpProbe (path: string) periodSeconds initialDelaySeconds =
    new ProbeArgs(
        HttpGet = new HTTPGetActionArgs(Path = input path, Port = containerPort),
        InitialDelaySeconds = initialDelaySeconds,
        PeriodSeconds = periodSeconds
    )

let private crackerJokesDeployment namespaceName (revision: string) options =
    let container =
        new ContainerArgs(
            Name = input appName,
            Image = input imageName,
            // The tag never changes, so without this a rollout would keep the stale layer.
            ImagePullPolicy = input "Always",
            Ports = inputList [ input (new ContainerPortArgs(ContainerPortValue = containerPort)) ],
            StartupProbe = httpProbe healthPath 5 3,
            ReadinessProbe = httpProbe healthPath 15 3,
            LivenessProbe = httpProbe healthPath 30 5,
            // The existing workloads in this estate declare nothing, but a small pod sharing a
            // production cluster should say what it wants. No CPU limit: throttling a web server is
            // worse than letting it burst.
            Resources =
                new ResourceRequirementsArgs(
                    Requests =
                        inputMap
                            [
                                ("cpu", input "50m")
                                ("memory", input "96Mi")
                            ],
                    Limits = inputMap [ ("memory", input "192Mi") ]
                )
        )

    let template =
        new PodTemplateSpecArgs(
            Metadata =
                new ObjectMetaArgs(
                    Labels = inputMap commonLabels,
                    // This is what actually ships a new build. With an immutable latest tag nothing
                    // else in this program changes between pushes, so Pulumi would report no diff
                    // and the pod would never restart. Stamping the commit here rolls out a new
                    // ReplicaSet, which then pulls the new image.
                    Annotations = inputMap [ ("cracker-jokes/revision", input revision) ]
                ),
            Spec =
                new PodSpecArgs(
                    Containers = inputList [ input container ],
                    ImagePullSecrets = inputList [ input (new LocalObjectReferenceArgs(Name = input pullSecretName)) ]
                )
        )

    let spec =
        new DeploymentSpecArgs(
            // One pod, deliberately: the rotation is in-memory process state, so a second replica
            // would hand out items from its own independent deck.
            Replicas = 1,
            Selector = new LabelSelectorArgs(MatchLabels = appLabel),
            Template = template
        )

    new Pulumi.Kubernetes.Apps.V1.Deployment(
        appName,
        new DeploymentArgs(Metadata = objectMeta namespaceName appName, Spec = spec),
        options
    )

let private crackerJokesService namespaceName options =
    let port =
        new ServicePortArgs(Name = "http", Port = 80, Protocol = "TCP", TargetPort = containerPort)

    let spec =
        new ServiceSpecArgs(Ports = inputList [ input port ], Type = "ClusterIP", Selector = appLabel)

    new Service(
        $"{appName}-svc",
        new ServiceArgs(Metadata = objectMeta namespaceName $"{appName}-svc", Spec = spec),
        options
    )

/// TLS is an ACM certificate on an annotation rather than a TLS secret, which is how every ALB
/// ingress in this estate is done.
let private certificateArn (hostName: string) =
    if hostName.EndsWith "footy-admin.click" then
        "arn:aws:acm:eu-west-1:516432363309:certificate/42cade55-c4e1-42b8-924e-6905db3ad7da"
    elif hostName.EndsWith "fty-eks.click" then
        "arn:aws:acm:eu-west-1:516432363309:certificate/c3e80944-4d59-4839-af1b-371c1826f147"
    else
        failwith $"Unknown host name - no certificate ARN: {hostName}"

let private listenPorts = """[{"HTTP": 80}, {"HTTPS": 443}]"""

let private crackerJokesIngress namespaceName (hostName: string) (serviceName: Input<string>) options =
    let annotations =
        inputMap
            [
                // Joins the shared ALB that already serves the other footy-admin.click hosts, so no
                // new load balancer is provisioned for this.
                ("alb.ingress.kubernetes.io/group.name", input "production-secure")
                ("alb.ingress.kubernetes.io/group.order", input "200")
                ("alb.ingress.kubernetes.io/listen-ports", input listenPorts)
                ("alb.ingress.kubernetes.io/ssl-redirect", input "443")
                ("alb.ingress.kubernetes.io/certificate-arn", input (certificateArn hostName))
                ("alb.ingress.kubernetes.io/scheme", input "internet-facing")
                ("alb.ingress.kubernetes.io/target-type", input "ip")

                // No auth annotations: this host is deliberately open, so that several phones round
                // a table can read a joke without anyone having to sign in.

                ("alb.ingress.kubernetes.io/healthcheck-path", input healthPath)
                ("alb.ingress.kubernetes.io/healthcheck-interval-seconds", input "30")
                ("alb.ingress.kubernetes.io/healthcheck-timeout-seconds", input "5")
                ("alb.ingress.kubernetes.io/healthy-threshold-count", input "2")
                ("alb.ingress.kubernetes.io/unhealthy-threshold-count", input "2")
            ]

    let backend =
        new IngressBackendArgs(
            Service = new IngressServiceBackendArgs(Name = serviceName, Port = new ServiceBackendPortArgs(Number = 80))
        )

    let path =
        new HTTPIngressPathArgs(Backend = backend, Path = "/", PathType = "Prefix")

    let rule =
        new IngressRuleArgs(
            Host = input hostName,
            Http = new HTTPIngressRuleValueArgs(Paths = inputList [ input path ])
        )

    let metadata =
        new ObjectMetaArgs(
            Name = input $"{appName}-ingress-alb",
            Namespace = namespaceName,
            Labels = inputMap commonLabels,
            Annotations = annotations
        )

    new Pulumi.Kubernetes.Networking.V1.Ingress(
        $"{appName}-ingress-alb",
        new IngressArgs(
            Metadata = metadata,
            Spec = new IngressSpecArgs(IngressClassName = "alb", Rules = inputList [ input rule ])
        ),
        options
    )

let infra () =
    let stackName = Deployment.Instance.StackName

    let namespaceName, hostName =
        match stackName with
        | "prod" -> ("production", "christmas.footy-admin.click")
        | _ -> failwith $"Unknown stack name: {stackName}"

    let config = Config()

    // CI passes the commit sha. A hand-run up leaves it alone rather than causing a diff on every
    // preview; to roll out by hand use: kubectl -n christmas rollout restart deployment
    let revision =
        config.Get("revision") |> Option.ofObj |> Option.defaultValue "manual"

    // The production namespace already exists and is not ours to manage, so nothing is created for
    // it and there is no ordering edge to add here.
    let options = CustomResourceOptions()

    let deployment = crackerJokesDeployment namespaceName revision options
    let service = crackerJokesService namespaceName options

    // Take the name from the resource rather than a literal, so Pulumi orders service before ingress.
    let serviceName = service.Metadata.Apply(fun data -> data.Name) |> io

    let ingress = crackerJokesIngress namespaceName hostName serviceName options

    dict
        [
            "url", $"https://{hostName}" :> obj
            "namespace", namespaceName :> obj
            "revision", revision :> obj
            "deployment", (deployment.Metadata.Apply(fun data -> data.Name)) :> obj
            "ingress", (ingress.Metadata.Apply(fun data -> data.Name)) :> obj
        ]

[<EntryPoint>]
let main _ = Deployment.run infra
