// One-off conversion of the hand-pasted markdown in data/ into the JSON the app reads.
// Run from the repo root:  dotnet fsi tools/convert-data.fsx
// The markdown stays the source of record; re-run this and commit the result after editing it.

open System
open System.IO
open System.Text.Json
open System.Text.Encodings.Web
open System.Text.RegularExpressions

let repoRoot = Path.Combine(__SOURCE_DIRECTORY__, "..")
let dataDir = Path.Combine(repoRoot, "data")
let outDir = Path.Combine(repoRoot, "src", "CrackerJokes", "content")

/// Read a file and normalise line endings, so the parsers only ever see \n.
let readText name =
    File.ReadAllText(Path.Combine(dataDir, name)).Replace("\r\n", "\n").Replace("\r", "\n")

/// Blank-line separated blocks, trimmed, with empties dropped.
let blocks (text: string) =
    Regex.Split(text, @"\n\s*\n")
    |> Array.map (fun b -> b.Trim())
    |> Array.filter (fun b -> b <> "")

let numbered = Regex(@"^(\d+)\.\s+")

// ---------------------------------------------------------------- jokes

type Joke = { id: int; lines: string[] }

/// `N. setup` then one or more further paragraphs, up to the next number.
/// Most jokes are two paragraphs; #5 is a five-part knock-knock, hence `lines` and not setup/punchline.
let parseJokes text =
    let mutable jokes = []
    let mutable current = None

    for block in blocks text do
        if block.StartsWith "#" then
            () // the date and title headings
        else
            let m = numbered.Match block

            if m.Success then
                current
                |> Option.iter (fun (id, parts) -> jokes <- (id, List.rev parts) :: jokes)

                let id = int m.Groups[1].Value
                current <- Some(id, [ block.Substring(m.Length).Trim() ])
            else
                match current with
                | Some(id, parts) -> current <- Some(id, block :: parts)
                | None -> failwithf "Joke text before any number: %s" block

    current
    |> Option.iter (fun (id, parts) -> jokes <- (id, List.rev parts) :: jokes)

    jokes
    |> List.rev
    |> List.map (fun (id, parts) ->
        {
            id = id
            lines = parts |> List.toArray
        })

// --------------------------------------------------------------- quotes

type Quote =
    {
        id: int
        text: string
        author: string
        source: string
    }

/// Each quote is a two-line block (text, byline) and the blocks are separated by a stray
/// "Copy" left over from the web page it was pasted from. The last one has no trailing Copy.
let parseAdams text =
    blocks text
    |> Array.filter (fun b -> b <> "Copy")
    |> Array.map (fun b ->
        match b.Split '\n' with
        | [| quote; author |] -> (quote.Trim(), author.Trim())
        | other -> failwithf "Expected a quote and a byline, got %d lines: %s" other.Length b)

/// `N. "quote" (Book)`. #27 is dialogue that runs across two lines with no blank between,
/// so continuation lines are joined before the trailing source is taken off.
let parsePratchett (text: string) =
    let lines = text.Split '\n'
    let mutable quotes = []
    let mutable current = None

    for line in lines do
        let trimmed = line.Trim()

        if trimmed <> "" then
            let m = numbered.Match trimmed

            if m.Success then
                current
                |> Option.iter (fun (id, parts) -> quotes <- (id, List.rev parts) :: quotes)

                current <- Some(int m.Groups[1].Value, [ trimmed.Substring(m.Length).Trim() ])
            else
                match current with
                | Some(id, parts) -> current <- Some(id, trimmed :: parts)
                | None -> failwithf "Quote text before any number: %s" trimmed

    current
    |> Option.iter (fun (id, parts) -> quotes <- (id, List.rev parts) :: quotes)

    let sourceSuffix = Regex(@"\s*\(([^)]+)\)\s*$")

    quotes
    |> List.rev
    |> List.map (fun (_, parts) ->
        let whole = String.Join(" ", parts)
        let m = sourceSuffix.Match whole

        if m.Success then
            (sourceSuffix.Replace(whole, "").Trim(), m.Groups[1].Value.Trim())
        else
            (whole.Trim(), ""))

// ----------------------------------------------------------------- main

let jokes = parseJokes (readText "dad-jokes.md")

let adams = parseAdams (readText "adams-quotes.md")
let pratchett = parsePratchett (readText "pratchett-quotes.md")

let quotes =
    [
        yield! adams |> Array.map (fun (t, a) -> (t, a, ""))
        yield! pratchett |> List.map (fun (t, s) -> (t, "Terry Pratchett", s))
    ]
    |> List.mapi (fun i (text, author, source) ->
        {
            id = i + 1
            text = text
            author = author
            source = source
        })

// Relaxed escaping so the committed JSON stays readable UTF-8 rather than a wall of \uXXXX.
let options =
    JsonSerializerOptions(WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping)

Directory.CreateDirectory outDir |> ignore
File.WriteAllText(Path.Combine(outDir, "jokes.json"), JsonSerializer.Serialize(jokes, options))
File.WriteAllText(Path.Combine(outDir, "quotes.json"), JsonSerializer.Serialize(quotes, options))

printfn
    "jokes:     %d (paragraph counts: %A)"
    jokes.Length
    (jokes |> List.map (fun j -> j.lines.Length) |> List.countBy id)

printfn "adams:     %d" adams.Length
printfn "pratchett: %d" pratchett.Length
printfn "quotes:    %d" quotes.Length
printfn "written to %s" outDir
