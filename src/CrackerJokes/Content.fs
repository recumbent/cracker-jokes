/// The jokes and quotes, read once at startup from the JSON that tools/convert-data.fsx produces
/// out of the markdown in data/.
module CrackerJokes.Content

open System
open System.IO
open System.Text.Json

type Joke =
    {
        Id: int
        /// Paragraphs. Most jokes are a setup and a punchline, but the knock-knock has five parts,
        /// so this is deliberately not a setup/punchline pair.
        Lines: string[]
    }

type Quote =
    {
        Id: int
        Text: string
        Author: string
        /// The book, for Pratchett. The Adams quotes have no source.
        Source: string option
    }

/// The shape on disk. System.Text.Json builds records through their single constructor, but it can
/// only see public types - hence no `private` here - and it has no idea what an F# option is, so
/// the absent source arrives as an empty string and is mapped below.
type QuoteJson =
    {
        Id: int
        Text: string
        Author: string
        Source: string
    }

let private options = JsonSerializerOptions(PropertyNameCaseInsensitive = true)

let private load<'T> name =
    let path = Path.Combine(AppContext.BaseDirectory, "content", name)
    JsonSerializer.Deserialize<'T[]>(File.ReadAllText path, options)

let jokes: Joke[] = load<Joke> "jokes.json"

let quotes: Quote[] =
    load<QuoteJson> "quotes.json"
    |> Array.map (fun quote ->
        {
            Id = quote.Id
            Text = quote.Text
            Author = quote.Author
            Source =
                if String.IsNullOrWhiteSpace quote.Source then
                    None
                else
                    Some quote.Source
        })
