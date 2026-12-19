/// The deck is the only part of this app with behaviour worth defending, and the promise it makes -
/// nobody at the table sees the same item twice until the list is spent - is a property, not an
/// example. These sweep a thousand seeds rather than reach for FsCheck, which keeps the dependency
/// set to what the rest of the estate already uses and still fails with a reproducible seed.
module CrackerJokes.Tests.DeckTests

open System
open Xunit
open Faqt
open CrackerJokes

/// Jokes (52) and quotes (121), plus the degenerate sizes.
let private sizes =
    [
        1
        2
        52
        121
    ]

let private seeds = [ 0..999 ]

/// Draw `count` indices from a fresh deck over `n` items.
let private draw seed n count =
    let rng = Random(seed)
    let mutable state = Deck.empty

    [|
        for _ in 1..count ->
            let index, next = Deck.step rng n state
            state <- next
            index
    |]

[<Fact>]
let ``a cycle hands out every item exactly once`` () =
    for n in sizes do
        for seed in seeds do
            let drawn = draw seed n n

            (Array.sort drawn).Should().SequenceEqual([| 0 .. n - 1 |], $"n = {n}, seed = {seed}")
            |> ignore

[<Fact>]
let ``no item is handed out twice in a row, including across the reshuffle`` () =
    // Five cycles, so the seams between them are covered and not just the first one.
    for n in sizes do
        if n > 1 then
            for seed in seeds do
                let drawn = draw seed n (n * 5)

                let repeats = drawn |> Array.pairwise |> Array.filter (fun (a, b) -> a = b)

                repeats.Should().BeEmpty($"n = {n}, seed = {seed}") |> ignore

[<Fact>]
let ``two cycles are two complete passes over the same items`` () =
    for seed in seeds do
        let drawn = draw seed 52 104
        let first = drawn[..51]
        let second = drawn[52..]

        (Array.sort first).Should().SequenceEqual([| 0..51 |], $"seed = {seed}")
        |> ignore

        (Array.sort second).Should().SequenceEqual([| 0..51 |], $"seed = {seed}")
        |> ignore

[<Fact>]
let ``the order is actually shuffled between cycles`` () =
    // Any given cycle could legitimately repeat the previous order, but not across a thousand seeds.
    let identical =
        seeds
        |> List.filter (fun seed ->
            let drawn = draw seed 52 104
            drawn[..51] = drawn[52..])

    identical.Should().BeEmpty() |> ignore

[<Fact>]
let ``a changed item count reshuffles instead of running off the end`` () =
    // The content files can be regenerated with more or fewer items while a cycle is in flight.
    let rng = Random(7)
    let mutable state = Deck.empty

    for _ in 1..30 do
        let _, next = Deck.step rng 52 state
        state <- next

    // Now the same state is used against a much shorter list.
    for _ in 1..40 do
        let index, next = Deck.step rng 10 state
        state <- next
        index.Should().BeInRange(0, 9) |> ignore

[<Fact>]
let ``peeking returns the next item without consuming it`` () =
    let rng = Random(99)
    let peeked, state = Deck.peek rng 52 Deck.empty
    let drawn, _ = Deck.step rng 52 state

    drawn.Should().Be(peeked) |> ignore

[<Fact>]
let ``repeated peeks are stable`` () =
    let rng = Random(1234)
    let first, state = Deck.peek rng 52 Deck.empty
    let second, state = Deck.peek rng 52 state
    let third, _ = Deck.peek rng 52 state

    second.Should().Be(first) |> ignore
    third.Should().Be(first) |> ignore

[<Fact>]
let ``a single item deck keeps returning the only item`` () =
    (draw 0 1 5)
        .Should()
        .SequenceEqual(
            [|
                0
                0
                0
                0
                0
            |]
        )
    |> ignore

[<Fact>]
let ``a dealer refuses an empty deck`` () =
    Assert.Throws<ArgumentException>(fun () -> Deck.Dealer(0) |> ignore) |> ignore

[<Fact>]
let ``a dealer hands out a whole cycle without repeats`` () =
    // The agent wrapper, rather than the pure core.
    let dealer = Deck.Dealer(52, seed = 5)
    let drawn = [| for _ in 1..52 -> dealer.Next() |]

    (Array.sort drawn).Should().SequenceEqual([| 0..51 |]) |> ignore
