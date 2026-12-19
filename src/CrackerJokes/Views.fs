/// Server-rendered markup. There is no hand-written JavaScript: htmx swaps the card and the tabs
/// are ordinary links, so every page works with scripting switched off.
module CrackerJokes.Views

open Falco.Markup
open Falco.Htmx
open CrackerJokes.Content

type Tab =
    | Jokes
    | Quotes

let path =
    function
    | Jokes -> "/jokes"
    | Quotes -> "/quotes"

let nextPath =
    function
    | Jokes -> "/jokes/next"
    | Quotes -> "/quotes/next"

let private label =
    function
    | Jokes -> "Jokes"
    | Quotes -> "Quotes"

let private advanceLabel =
    function
    | Jokes -> "New joke"
    | Quotes -> "New quote"

/// The swappable part of the page. The id is what htmx targets, so both cards carry it.
let jokeCard (joke: Joke) =
    _div
        [
            _id_ "card"
            _class_ "card"
        ]
        [ for line in joke.Lines -> _p [ _class_ "line" ] [ _text line ] ]

let quoteCard (quote: Quote) =
    let attribution =
        match quote.Source with
        | Some source ->
            [
                _text quote.Author
                _span [ _class_ "source" ] [ _text source ]
            ]
        | None -> [ _text quote.Author ]

    _div
        [
            _id_ "card"
            _class_ "card"
        ]
        [
            _p [ _class_ "quote" ] [ _text quote.Text ]
            _p [ _class_ "attribution" ] attribution
        ]

let private tabLink active tab =
    let attrs =
        [
            _href_ (path tab)
            _class_ (if tab = active then "tab tab-current" else "tab")
        ]

    let attrs =
        if tab = active then
            attrs @ [ Attr.create "aria-current" "page" ]
        else
            attrs

    _a attrs [ _text (label tab) ]

/// The advance control is an anchor, not a button: htmx intercepts it and swaps the card, but
/// without scripting the href still reloads the page and serves the next item.
let private advance active =
    _a
        [
            _href_ (path active)
            _class_ "advance"
            Hx.get (nextPath active)
            Hx.targetCss "#card"
            Hx.swapOuterHtml
        ]
        [ _text (advanceLabel active) ]

let page (active: Tab) (card: XmlNode) =
    _html
        [ _lang_ "en" ]
        [
            _head
                []
                [
                    _meta [ _charset_ "utf-8" ]
                    _meta
                        [
                            _name_ "viewport"
                            _content_ "width=device-width, initial-scale=1, viewport-fit=cover"
                        ]
                    _meta
                        [
                            _name_ "color-scheme"
                            _content_ "light dark"
                        ]
                    _meta
                        [
                            _name_ "theme-color"
                            _content_ "#0f2a1d"
                        ]
                    _title [] [ _text "Cracker Jokes" ]
                    _link
                        [
                            _rel_ "stylesheet"
                            _href_ "/app.css"
                        ]
                    _link
                        [
                            _rel_ "manifest"
                            _href_ "/manifest.webmanifest"
                        ]
                    _link
                        [
                            _rel_ "icon"
                            _type_ "image/svg+xml"
                            _href_ "/icon.svg"
                        ]
                    _link
                        [
                            _rel_ "apple-touch-icon"
                            _href_ "/icon.svg"
                        ]
                    _script
                        [
                            _src_ "/htmx.min.js"
                            _defer_
                        ]
                        []
                ]
            _body
                []
                [
                    _main
                        [ _class_ "stage" ]
                        [
                            card
                            advance active
                        ]
                    _nav
                        [ _class_ "tabs" ]
                        [
                            tabLink active Jokes
                            tabLink active Quotes
                        ]
                ]
        ]
