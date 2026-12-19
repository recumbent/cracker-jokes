module CrackerJokes.Program

open System
open Falco
open Falco.Markup
open Falco.Routing
open Microsoft.AspNetCore.Builder
open Microsoft.AspNetCore.Http
open CrackerJokes

// One deck each, shared by everyone: that is what stops two people at the table being handed the
// same joke before the list has been worked through.
let private jokeDeck = Deck.Dealer(Content.jokes.Length)
let private quoteDeck = Deck.Dealer(Content.quotes.Length)

let private headerHas (ctx: HttpContext) (name: string) (token: string) =
    match ctx.Request.Headers.TryGetValue name with
    | true, values -> values.ToString().Contains(token, StringComparison.OrdinalIgnoreCase)
    | _ -> false

/// Browsers and chat apps fetch links speculatively to build previews. Those requests would
/// consume an item nobody ever reads, so they get a look at the next item without taking it.
let private isSpeculative ctx =
    headerHas ctx "Sec-Purpose" "prefetch"
    || headerHas ctx "Sec-Purpose" "prerender"
    || headerHas ctx "Purpose" "prefetch"
    || headerHas ctx "X-Moz" "prefetch"
    || headerHas ctx "X-Purpose" "preview"
    // Anything not asking for HTML is a crawler or a probe, not a reader.
    || not (headerHas ctx "Accept" "text/html")

let private drawFrom (deck: Deck.Dealer) ctx =
    if isSpeculative ctx then deck.Peek() else deck.Next()

let private nextJoke ctx = Content.jokes[drawFrom jokeDeck ctx]
let private nextQuote ctx = Content.quotes[drawFrom quoteDeck ctx]

/// Fragments are rendered without a doctype, unlike Response.ofHtml, so htmx swaps clean markup.
let private ofCard card ctx =
    Response.ofHtmlString (XmlNodeRenderer.renderNode card) ctx

let private endpoints =
    [
        get "/" (Response.redirectTemporarily "/jokes")

        get "/jokes" (fun ctx -> Response.ofHtml (Views.page Views.Jokes (Views.jokeCard (nextJoke ctx))) ctx)
        get "/quotes" (fun ctx -> Response.ofHtml (Views.page Views.Quotes (Views.quoteCard (nextQuote ctx))) ctx)

        get "/jokes/next" (fun ctx -> ofCard (Views.jokeCard (nextJoke ctx)) ctx)
        get "/quotes/next" (fun ctx -> ofCard (Views.quoteCard (nextQuote ctx)) ctx)

        // The name the ALB health check and the pod probes agree on across this estate.
        get "/alive" (Response.ofPlainText "ok")

        get "/robots.txt" (Response.ofPlainText "User-agent: *\nDisallow: /\n")
    ]

[<EntryPoint>]
let main args =
    let bldr = WebApplication.CreateBuilder(args)
    let wapp = bldr.Build()

    wapp.UseStaticFiles() |> ignore
    wapp.UseRouting().UseFalco(endpoints).Run()

    0
