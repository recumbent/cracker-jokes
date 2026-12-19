/// Shared rotation over a list of items.
///
/// The whole point of this module is that everyone at the table draws from one deck: items are
/// handed out in a shuffled order, every item appears exactly once per cycle, and only when the
/// cycle is exhausted is the list shuffled again. The core is pure index arithmetic over an
/// item count, so it can be tested without any content.
module CrackerJokes.Deck

open System

/// Fisher-Yates over the indices 0 .. n-1.
let shuffle (rng: Random) (n: int) =
    let order = Array.init n id

    for i in n - 1 .. -1 .. 1 do
        let j = rng.Next(i + 1)
        let swap = order[i]
        order[i] <- order[j]
        order[j] <- swap

    order

/// Shuffle for the next cycle, keeping `avoid` out of first place. Without this the last item of
/// one cycle can be the first of the next, which is the one way "every item once" still shows
/// someone the same joke twice in a row.
let reshuffle (rng: Random) (n: int) (avoid: int option) =
    let order = shuffle rng n

    match avoid with
    | Some last when n > 1 && order[0] = last ->
        let j = 1 + rng.Next(n - 1)
        let swap = order[0]
        order[0] <- order[j]
        order[j] <- swap
    | _ -> ()

    order

type State =
    {
        Order: int[]
        Cursor: int
        Last: int option
    }

/// An empty order, so the first draw always shuffles.
let empty =
    {
        Order = Array.empty
        Cursor = 0
        Last = None
    }

/// Reshuffle if the cycle is spent, or if the item count has changed under us (which happens when
/// the content files are regenerated) - otherwise the cursor would index past the end.
let private ensureOrder rng n state =
    if state.Cursor >= state.Order.Length || state.Order.Length <> n then
        { state with
            Order = reshuffle rng n state.Last
            Cursor = 0
        }
    else
        state

/// The item a draw would return, without consuming it.
let peek rng n state =
    let state = ensureOrder rng n state
    state.Order[state.Cursor], state

/// Take the next item and advance.
let step rng n state =
    let state = ensureOrder rng n state
    let index = state.Order[state.Cursor]

    index,
    { state with
        Cursor = state.Cursor + 1
        Last = Some index
    }

type private Message =
    | Draw of AsyncReplyChannel<int>
    | Glance of AsyncReplyChannel<int>

/// Serialises draws against one shared cycle.
///
/// An agent rather than an interlocked counter: exhaust-and-reshuffle is a read-modify-write
/// across three fields, so two requests arriving together at the end of a cycle could otherwise
/// both reshuffle, and one of them would hand back an item from an order that no longer exists.
type Dealer(count: int, ?seed: int) =
    do
        if count < 1 then
            invalidArg (nameof count) "A deck needs at least one item."

    let rng =
        match seed with
        | Some seed -> Random(seed)
        | None -> Random()

    let agent =
        MailboxProcessor.Start(fun inbox ->
            let rec loop state =
                async {
                    match! inbox.Receive() with
                    | Draw reply ->
                        let index, state = step rng count state
                        reply.Reply index
                        return! loop state
                    | Glance reply ->
                        let index, state = peek rng count state
                        reply.Reply index
                        return! loop state
                }

            loop empty)

    /// Take the next item, advancing the shared cycle.
    member _.Next() = agent.PostAndReply Draw

    /// Look at the next item without consuming it.
    member _.Peek() = agent.PostAndReply Glance
