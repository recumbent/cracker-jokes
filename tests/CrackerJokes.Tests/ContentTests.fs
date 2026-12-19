/// Guards against a bad regeneration of the content files landing silently: the parsers in
/// tools/convert-data.fsx are the kind of thing that quietly drops an item.
module CrackerJokes.Tests.ContentTests

open Xunit
open Faqt
open CrackerJokes

[<Fact>]
let ``all 52 jokes are present`` () =
    Content.jokes.Length.Should().Be(52) |> ignore

[<Fact>]
let ``all 121 quotes are present`` () =
    // 81 Adams plus 40 Pratchett.
    Content.quotes.Length.Should().Be(121) |> ignore

[<Fact>]
let ``every joke has at least a setup and a punchline`` () =
    let thin = Content.jokes |> Array.filter (fun joke -> joke.Lines.Length < 2)

    thin.Should().BeEmpty() |> ignore

[<Fact>]
let ``the knock-knock joke kept all five of its parts`` () =
    let knockKnock = Content.jokes |> Array.filter (fun joke -> joke.Lines.Length = 5)

    knockKnock.Length.Should().Be(1) |> ignore

[<Fact>]
let ``no joke line is blank`` () =
    let blank =
        Content.jokes
        |> Array.collect (fun joke -> joke.Lines)
        |> Array.filter (fun line -> System.String.IsNullOrWhiteSpace line)

    blank.Should().BeEmpty() |> ignore

[<Fact>]
let ``every quote has text and an author`` () =
    let incomplete =
        Content.quotes
        |> Array.filter (fun quote ->
            System.String.IsNullOrWhiteSpace quote.Text
            || System.String.IsNullOrWhiteSpace quote.Author)

    incomplete.Should().BeEmpty() |> ignore

[<Fact>]
let ``every Pratchett quote names its book and no Adams quote has one`` () =
    let pratchett =
        Content.quotes |> Array.filter (fun quote -> quote.Author = "Terry Pratchett")

    let adams =
        Content.quotes |> Array.filter (fun quote -> quote.Author = "Douglas Adams")

    pratchett.Length.Should().Be(40) |> ignore
    adams.Length.Should().Be(81) |> ignore

    (pratchett |> Array.filter (fun q -> q.Source.IsNone)).Should().BeEmpty()
    |> ignore

    (adams |> Array.filter (fun q -> q.Source.IsSome)).Should().BeEmpty() |> ignore

[<Fact>]
let ``quote ids are unique`` () =
    (Content.quotes |> Array.map (fun q -> q.Id) |> Array.distinct).Length.Should().Be(Content.quotes.Length)
    |> ignore
