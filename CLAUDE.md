# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

A two-tab mobile site — jokes and quotes — served to several phones round the Christmas dinner table. F# on Falco with HTMX, deployed as one pod on the `fty-eks` cluster at `christmas.footy-admin.click`.

## Commands

```bash
dotnet tool restore                      # fantomas, pinned, needed before the check below
dotnet build -c Release                  # whole solution (app, tests, infra)
dotnet test -c Release                   # 18 tests; the deck invariants are the ones that matter
dotnet fantomas --check ./               # CI fails on this, so run it before pushing
dotnet fantomas ./                       # ...and this to fix it

dotnet run --project src/CrackerJokes    # http://localhost:5000
dotnet fsi tools/convert-data.fsx        # regenerate the content JSON from data/*.md
```

Build the container without pushing it anywhere:

```bash
dotnet publish src/CrackerJokes/CrackerJokes.fsproj -t:PublishContainer -c Release \
  -p:ContainerArchiveOutputPath='C:\path\to\out.tar.gz'
```

Note `-t:` rather than `/t:` when running from Git Bash on Windows — MSYS rewrites a leading slash into a path and MSBuild then reports "Only one project can be specified". The CI workflow runs on Linux, where `/t:PublishContainer` is correct.

Pulumi is run from `infra/`, against the ambient kubeconfig (`pulumi preview --stack prod` first; CI runs `up`).

## The deck

`src/CrackerJokes/Deck.fs` is the only part with behaviour worth defending, and the one thing to understand before changing anything.

Items are handed out from **one deck shared by every visitor** — not per session, not per visitor. That is the actual requirement: two people at the same table must not be given the same joke until the whole list has been worked through, at which point it reshuffles and the cycle repeats. Consequences that are easy to break by accident:

- **Replicas must stay at 1.** The cycle is in-memory process state. A second pod would deal from its own independent deck and the guarantee silently disappears. This is why `infra/Program.fs` hard-codes `Replicas = 1`.
- **A `MailboxProcessor`, not a counter.** Exhaust-and-reshuffle is a read-modify-write across three fields; two requests arriving together at the end of a cycle would otherwise both reshuffle, and one would be answered from an order that no longer exists.
- **The reshuffle deliberately avoids repeating the last item first.** Without it, "every item exactly once per cycle" still shows someone the same joke twice across the seam. There is a test that fails if this is removed — it was checked by breaking it.
- **Speculative requests peek instead of drawing.** The site is public, so crawlers and chat-app link previews hit it; each such request would otherwise consume an item nobody read. `Program.fs` treats prefetch headers, and anything not asking for `text/html`, as non-readers.

The pure core (`shuffle`/`reshuffle`/`peek`/`step`) takes a `Random` and an item count, which is what makes it testable; `DeckTests.fs` sweeps a thousand seeds rather than using FsCheck, so a failure is reproducible and no dependency is added.

## Content

`data/*.md` is the source of record — three differently-shaped files pasted from the web. The app never parses them. `tools/convert-data.fsx` converts them once into `src/CrackerJokes/content/{jokes,quotes}.json`, which **is committed**; editing the markdown means re-running the script and committing the result.

Three parsing details, each load-bearing and each verified against the files: joke #5 is a five-part knock-knock, hence `Lines: string[]` rather than a setup/punchline pair; the Adams file separates quotes with stray `Copy` lines and its last quote has none; Pratchett #27 runs across two lines. `ContentTests.fs` pins the counts (52 jokes, 81 Adams + 40 Pratchett) so a bad regeneration cannot pass quietly.

## Deployment

Every push to `main` builds, tests, publishes `ghcr.io/recumbent/cracker-jokes:latest` and runs `pulumi up`.

**The image tag never changes, so the `revision` config key is what actually ships a build.** Pulumi would otherwise see no diff between pushes, report no changes, and the pod would never restart or pull the new `latest`. CI passes the commit sha, which lands in a pod template annotation and forces a new ReplicaSet; `ImagePullPolicy = "Always"` then fetches the new image. Remove that and deploys silently stop taking effect. A hand-run `pulumi up` leaves `revision` as `manual` on purpose, to avoid a diff on every preview — roll out by hand with `kubectl -n production rollout restart deployment cracker-jokes`.

It deploys into the existing **`production`** namespace rather than one of its own, and the program deliberately does not create or manage that namespace. The reason is the image pull secret: `ghcr.io/recumbent/cracker-jokes` is a private package, the `ghcr-dockerconfig` secret already lives in `production` (it is what `UnmatchedBulkUpdater` pulls with), and secrets do not cross namespaces. A namespace of its own would need its own copy of those credentials before the pod could pull anything.

The ingress joins the existing shared ALB via `group.name: production-secure`, so no load balancer is provisioned for this. TLS is an ACM certificate ARN on an annotation, not a TLS secret — that is how every ALB ingress in this estate works. The host is deliberately **open**: no OIDC annotations, because several phones at a table cannot each complete a Google sign-in.

**DNS is automatic and needs nothing here.** An `external-dns` v0.10.2 controller runs in the cluster's `default` namespace with `--source=ingress` and no domain or annotation filter, so it creates the Route 53 alias for `christmas.footy-admin.click` from the ingress's `spec.rules[].host`, alongside a TXT ownership record. Note that none of the Pulumi repos reference external-dns, so grepping the code suggests DNS is manual - it isn't. Its default `sync` policy also means the record is removed if the ingress is deleted.

## Conventions

F# compile order is significant and set explicitly in each `.fsproj`: `Deck.fs` → `Content.fs` → `Views.fs` → `Program.fs`, with `Deck` depending on nothing.

Views use Falco.Markup's underscore style (`_div`, `_class_`, `_text`), matching the current Falco.Htmx docs; the `Elem.*`/`Attr.*` API also exists in the same package, so don't be surprised by either. htmx is vendored in `wwwroot/` rather than loaded from a CDN. `infra/Program.fs` carries `#nowarn "3391"` because Pulumi's args API is built around implicit conversions to `Input<_>`.
