/// The translation engines (`translators.py`): Google Cloud Translation, Azure AI Translator and DeepL. Azure and
/// DeepL keep the protected terms (names, tools) untouched with engine-specific markup; Google does not, because its
/// no-translate spans leave stray spaces around the terms.
module Humanizer.Translators

open System
open System.Net
open System.Text
open System.Text.RegularExpressions
open System.Text.Json.Nodes
open System.Threading
open System.Threading.Tasks
open Humanizer.Types
open Humanizer.Http

/// Always protected: ".NET" loses its dot to a sentence break, and "CI/CD" gets spelled out.
let defaultProtected = [ ".NET"; "CI/CD"; "C#"; "C++" ]

let private chunkLimit = 4500

/// One pattern for all terms, longest first. A term only matches as a whole word ("Azure" not inside "Azurean").
let private protectPattern (terms: string list) : Regex option =
    let unique =
        terms
        |> List.map (fun term -> term.Trim())
        |> List.filter (fun term -> term <> "")
        |> List.distinct
        |> List.sortByDescending Strings.codePoints
    if unique.IsEmpty then None
    else
        let alternatives = String.Join("|", unique |> List.map Regex.Escape)
        Some(Regex("(?<![A-Za-z0-9])(?:" + alternatives + ")(?![A-Za-z0-9])"))

/// Escapes &, < and > only; quotes stay as they are.
let private escapeHtml (text: string) : string =
    text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;")

/// Wraps each protected term in the engine's no-translate markup (`wrap` gets the escaped term). Returns the marked
/// text and whether anything was marked. The whole text is escaped when marked, so the engine must read it as markup.
let markProtected (text: string) (terms: string list) (wrap: string -> string) : string * bool =
    match protectPattern terms with
    | None -> text, false
    | Some pattern when not (pattern.IsMatch text) -> text, false
    | Some pattern ->
        let builder = StringBuilder()
        let mutable last = 0
        for m in pattern.Matches text do
            builder.Append(escapeHtml (text.Substring(last, m.Index - last))) |> ignore
            builder.Append(wrap (escapeHtml m.Value)) |> ignore
            last <- m.Index + m.Length
        builder.Append(escapeHtml (text.Substring last)) |> ignore
        builder.ToString(), true

let private tagPattern = Regex(@"</?(?:x|mstrans:dictionary)\b[^>]*>")

/// Drops the no-translate tags and undoes the escaping.
let unmark (text: string) : string =
    WebUtility.HtmlDecode(tagPattern.Replace(text, ""))

/// Azure's own "do not translate" markup: the term is its own translation.
let azureDictionary (term: string) : string =
    $"<mstrans:dictionary translation=\"{term}\">{term}</mstrans:dictionary>"

/// DeepL ignores the `<x>` tags when `ignore_tags` names them.
let deeplTag (term: string) : string = "<x>" + term + "</x>"

/// Splits at sentence ends into chunks of at most `maxLen` code points.
let splitText (text: string) (maxLen: int) : string list =
    let sentences = Regex.Split(text, @"(?<=[.!?。！？])\s+") |> List.ofArray
    let chunks = ResizeArray<string>()
    let mutable current = ""
    for sentence in sentences do
        if Strings.codePoints current + Strings.codePoints sentence + 1 > maxLen then
            if current <> "" then chunks.Add current
            current <- sentence
        else
            current <- (current + " " + sentence).Trim()
    if current <> "" then chunks.Add current
    if chunks.Count = 0 then [ text ] else List.ofSeq chunks

let private field name node = child name node
let private index i node = element i node

/// Translates a text that may be longer than one request allows: long texts go chunk by chunk, in order, and the
/// pieces are joined with a space. Shorter texts go straight through.
let private translateInChunks (text: string) (translateChunk: string -> Task<string>) : Task<string> =
    task {
        if Strings.codePoints text > chunkLimit then
            let parts = ResizeArray<string>()
            for chunk in splitText text chunkLimit do
                let! translated = translateChunk chunk
                parts.Add translated
            return String.Join(" ", parts)
        else
            return! translateChunk text
    }

// ---------------------------------------------------------------------------------------------
// Google Cloud Translation v2
// ---------------------------------------------------------------------------------------------

let google (deps: Deps) (ct: CancellationToken) (apiKey: string) (source: string) (target: string) (text: string) : Task<string> =
    task {
        if apiKey = "" then
            raise (ConfigError "Google Cloud Translation API key is empty. Set api_keys.google_api_key or the GOOGLE_API_KEY environment variable.")

        let translateChunk (chunk: string) : Task<string> =
            task {
                let body =
                    jobj [ "q", jstr chunk; "source", jstr source; "target", jstr target; "format", jstr "text" ]
                let call () =
                    postJson deps ct 60 "https://translation.googleapis.com/language/translate/v2" [ "key", apiKey ] [] body
                let! reply = withRetry deps ct call
                let translated =
                    reply
                    |> field "data"
                    |> Option.bind (field "translations")
                    |> Option.bind (index 0)
                    |> Option.bind (field "translatedText")
                    |> Option.bind asText
                    |> Option.defaultWith (fun () -> raise (EngineError $"Unexpected Google Translate response: {reply.ToJsonString()}"))
                return WebUtility.HtmlDecode translated
            }

        return! translateInChunks text translateChunk
    }

// ---------------------------------------------------------------------------------------------
// Azure AI Translator v3.0
// ---------------------------------------------------------------------------------------------

let azure
    (deps: Deps)
    (ct: CancellationToken)
    (apiKey: string)
    (endpoint: string)
    (source: string)
    (target: string)
    (protect: string list)
    (text: string)
    : Task<string> =
    task {
        if apiKey = "" || endpoint = "" then
            raise (ConfigError "Azure Translator needs both an endpoint and an API key.")

        let url = endpoint.TrimEnd('/') + "/translator/text/v3.0/translate"

        let translateChunk (chunk: string) : Task<string> =
            task {
                let body, marked = markProtected chunk protect azureDictionary
                let query =
                    [ "api-version", "3.0"
                      "from", source
                      "to", target
                      "textType", (if marked then "html" else "plain") ]
                let payload = jarr [ jobj [ "Text", jstr body ] :> JsonNode ]
                let headers = [ "Ocp-Apim-Subscription-Key", apiKey ]
                let call () = postJson deps ct 60 url query headers payload
                let! reply = withRetry deps ct call
                let translated =
                    reply
                    |> element 0
                    |> Option.bind (field "translations")
                    |> Option.bind (index 0)
                    |> Option.bind (field "text")
                    |> Option.bind asText
                    |> Option.defaultWith (fun () -> raise (EngineError $"Unexpected Azure Translator response: {reply.ToJsonString()}"))
                return if marked then unmark translated else translated
            }

        return! translateInChunks text translateChunk
    }

// ---------------------------------------------------------------------------------------------
// DeepL v2
// ---------------------------------------------------------------------------------------------

let deepl (deps: Deps) (ct: CancellationToken) (apiKey: string) (source: string) (target: string) (protect: string list) (text: string) : Task<string> =
    task {
        if apiKey = "" then
            raise (ConfigError "DeepL API key is empty.")

        // Free-plan keys end in ":fx" and use their own host.
        let host = if apiKey.EndsWith(":fx", StringComparison.Ordinal) then "https://api-free.deepl.com" else "https://api.deepl.com"
        let sourceCode = source.ToUpperInvariant().Split('-').[0]
        let targetCode =
            match target.ToUpperInvariant() with
            | "EN" -> "EN-US"
            | "PT" -> "PT-PT"
            | "ZH-HANS" -> "ZH"
            | other -> other

        let translateChunk (chunk: string) : Task<string> =
            task {
                let body, marked = markProtected chunk protect deeplTag
                let payload =
                    jobj
                        [ "text", jarr [ jstr body ] :> JsonNode
                          "source_lang", jstr sourceCode
                          "target_lang", jstr targetCode
                          "split_sentences", jstr "1"
                          "preserve_formatting", jbool true ]
                if marked then
                    payload["tag_handling"] <- jstr "xml"
                    payload["ignore_tags"] <- jarr [ jstr "x" ]
                let headers = [ "Authorization", "DeepL-Auth-Key " + apiKey ]
                let call () = postJson deps ct 60 (host + "/v2/translate") [] headers payload
                let! reply = withRetry deps ct call
                let translated =
                    reply
                    |> field "translations"
                    |> Option.bind (index 0)
                    |> Option.bind (field "text")
                    |> Option.bind asText
                    |> Option.defaultWith (fun () -> raise (EngineError $"Unexpected DeepL response: {reply.ToJsonString()}"))
                return if marked then unmark translated else translated
            }

        return! translateInChunks text translateChunk
    }
