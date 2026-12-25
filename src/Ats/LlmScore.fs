/// Scoring by a model: redact, ask, find the JSON in the reply and read it as leniently as the source does
/// (`engine/llm/client.ts`, `routes/api/analyze/+server.ts`).
module Ats.LlmScore

open System
open System.Globalization
open System.Text.Json
open System.Text.Json.Nodes
open System.Text.RegularExpressions
open System.Threading
open System.Threading.Tasks
open Ats.Types
open Ats.Text
open Ats.Redact
open Ats.Prompts
open Ats.Scorer

// ---------------------------------------------------------------------------------------------
// Finding the JSON
// ---------------------------------------------------------------------------------------------

// built by hand so a repeated key takes its last value, as in JavaScript, where `JsonNode.Parse` would fail
let rec private toNode (element: JsonElement) : JsonNode =
    match element.ValueKind with
    | JsonValueKind.Object ->
        let fields = JsonObject()
        for property in element.EnumerateObject() do
            fields[property.Name] <- toNode property.Value
        fields
    | JsonValueKind.Array -> JsonArray [| for item in element.EnumerateArray() -> toNode item |]
    | JsonValueKind.Null -> null
    | _ -> JsonValue.Create(element.Clone())

let private tryParse (text: string) : JsonNode option =
    try
        use document = JsonDocument.Parse text
        Some(toNode document.RootElement)
    with :? JsonException -> None

let private fences = Regex("```json\n?|\n?```")

/// The reply as it is, then without code fences, then from the first brace to the last.
let extractJson (raw: string) : JsonNode option =
    let trimmed = jsTrim raw
    let cleaned = jsTrim (fences.Replace(trimmed, ""))

    let braces () =
        let start, finish = cleaned.IndexOf '{', cleaned.LastIndexOf '}'
        if start >= 0 && finish > start then tryParse (cleaned.Substring(start, finish - start + 1))
        else None

    tryParse trimmed
    |> Option.orElseWith (fun () -> tryParse cleaned)
    |> Option.orElseWith braces

// ---------------------------------------------------------------------------------------------
// Reading it, with JavaScript's conversions
// ---------------------------------------------------------------------------------------------

let private kind (node: JsonNode) : JsonValueKind =
    if isNull node then JsonValueKind.Null else node.GetValueKind()

let private field (name: string) (node: JsonNode) : JsonNode =
    match node with
    | :? JsonObject as fields -> fields[name]
    | _ -> null

let private exponentZeros = Regex("e([+-])0+")

// `String(value)`
let rec private asString (node: JsonNode) : string =
    match kind node with
    | JsonValueKind.String -> node.GetValue<string>()
    | JsonValueKind.True -> "true"
    | JsonValueKind.False -> "false"
    | JsonValueKind.Number ->
        let number = node.Deserialize<double>()
        if number = floor number && abs number < 1e21 then
            number.ToString("F0", CultureInfo.InvariantCulture)
        else
            exponentZeros.Replace(number.ToString("R", CultureInfo.InvariantCulture).ToLowerInvariant(), "e$1")
    | JsonValueKind.Array -> String.Join(",", [| for item in node.AsArray() -> if isNull item then "" else asString item |])
    | JsonValueKind.Object -> "[object Object]"
    | _ -> "null"

let private radixLiteral = Regex(@"^0(?:[xX][0-9a-fA-F]+|[bB][01]+|[oO][0-7]+)\z")
let private decimalLiteral = Regex(@"^[+-]?(?:Infinity|(?:[0-9]+(?:\.[0-9]*)?|\.[0-9]+)(?:[eE][+-]?[0-9]+)?)\z")

let private parseNumber (text: string) : float =
    let trimmed = jsTrim text
    if trimmed = "" then
        0.0
    elif radixLiteral.IsMatch trimmed then
        let radix =
            match Char.ToLowerInvariant trimmed[1] with
            | 'x' -> 16.0
            | 'b' -> 2.0
            | _ -> 8.0
        trimmed.Substring 2
        |> Seq.fold (fun total digit -> total * radix + float (Convert.ToInt32(string digit, 16))) 0.0
    elif decimalLiteral.IsMatch trimmed then
        Double.Parse(trimmed, CultureInfo.InvariantCulture)
    else
        nan

// `Number(value) || 0`
let private asNumber (node: JsonNode) : float =
    let number =
        match kind node with
        | JsonValueKind.Number -> node.Deserialize<double>()
        | JsonValueKind.True -> 1.0
        | JsonValueKind.String
        | JsonValueKind.Array -> parseNumber (asString node)
        | JsonValueKind.Object -> nan
        | _ -> 0.0
    if Double.IsNaN number then 0.0 else number

// `Boolean(value)`
let private truthy (node: JsonNode) : bool =
    match kind node with
    | JsonValueKind.True -> true
    | JsonValueKind.Number -> node.Deserialize<double>() <> 0.0
    | JsonValueKind.String -> node.GetValue<string>() <> ""
    | JsonValueKind.Array
    | JsonValueKind.Object -> true
    | _ -> false

// `String(value ?? fallback)`
let private textOr (fallback: string) (node: JsonNode) : string =
    if isNull node then fallback else asString node

let private score100 (node: JsonNode) : int =
    jsRound (max 0.0 (min 100.0 (asNumber node)))

// a fraction is rounded here, where the source would keep it: the F# count is whole
let private count (node: JsonNode) : int =
    jsRound (max -1e9 (min 1e9 (asNumber node)))

let private strings (node: JsonNode) : string list =
    match node with
    | :? JsonArray as items ->
        [ for item in items do
            if kind item = JsonValueKind.String then yield item.GetValue<string>() ]
    | _ -> []

let private impact (node: JsonNode) : Impact =
    match (if kind node = JsonValueKind.String then node.GetValue<string>() else "") with
    | "critical" -> Critical
    | "high" -> High
    | "low" -> Low
    | _ -> Medium

let private suggestions (node: JsonNode) : Suggestion list =
    match node with
    | :? JsonArray as items ->
        [ for item in items do
            match item with
            | :? JsonObject as fields when fields.ContainsKey "summary" ->
                yield
                    Structured
                        {| Summary = textOr "" fields["summary"]
                           Details = strings fields["details"]
                           Impact = impact fields["impact"]
                           Platforms = strings fields["platforms"] |}
            | _ when kind item = JsonValueKind.String -> yield Plain(item.GetValue<string>())
            | _ -> () ]
    | _ -> []

/// One system's result out of a reply, with safe defaults for whatever is missing or of the wrong kind.
let normalise (raw: JsonNode) : ScoreResult =
    if isNull raw then
        raise (EngineError "The model's reply had an empty result.")

    let breakdown = field "breakdown" raw
    let formatting = field "formatting" breakdown
    let keywords = field "keywordMatch" breakdown
    let sections = field "sections" breakdown
    let experience = field "experience" breakdown
    let education = field "education" breakdown

    { System = canonicalSystem (textOr "Unknown" (field "system" raw))
      Vendor = textOr "Unknown" (field "vendor" raw)
      OverallScore = score100 (field "overallScore" raw)
      PassesFilter = truthy (field "passesFilter" raw)
      Breakdown =
        { Formatting =
            { Score = float (score100 (field "score" formatting))
              Issues = strings (field "issues" formatting)
              Details = strings (field "details" formatting) }
          Keywords =
            { Score = score100 (field "score" keywords)
              Matched = strings (field "matched" keywords)
              Missing = strings (field "missing" keywords)
              SynonymMatched = strings (field "synonymMatched" keywords) }
          Sections =
            { Score = score100 (field "score" sections)
              Present = strings (field "present" sections)
              Missing = strings (field "missing" sections) }
          Experience =
            { Score = score100 (field "score" experience)
              QuantifiedBullets = count (field "quantifiedBullets" experience)
              TotalBullets = count (field "totalBullets" experience)
              ActionVerbCount = count (field "actionVerbCount" experience)
              Highlights = strings (field "highlights" experience) }
          Education =
            { Score = score100 (field "score" education)
              Notes = strings (field "notes" education) } }
      Suggestions = suggestions (field "suggestions" raw) }

// ---------------------------------------------------------------------------------------------
// The call
// ---------------------------------------------------------------------------------------------

let private cut (limit: int) (text: string) = text.Substring(0, min limit text.Length)

/// All six systems from one reply of the configured model. Contact details are redacted before the resume goes out.
/// Throws when the call fails or the reply holds no results.
let scoreLlm
    (deps: Deps)
    (settings: LlmSettings)
    (ct: CancellationToken)
    (resumeText: string)
    (jobDescription: string option)
    : Task<ScoreResult list> =
    task {
        ct.ThrowIfCancellationRequested()
        let resume = cut 50_000 resumeText

        if jsTrim resume = "" then
            raise (EngineError "There is no resume text to score.")

        let redacted = redact resume
        if redacted.Length > resumeLimit then
            deps.OnEvent (InputCut("Resume", resumeLimit, redacted.Length))
        match jobDescription with
        | Some job when job.Length > jobLimit -> deps.OnEvent (InputCut("Job post", jobLimit, job.Length))
        | _ -> ()

        let prompt = fullScoring redacted (jobDescription |> Option.map (cut 20_000))
        deps.OnEvent (Asking settings.Model)
        let clock = Diagnostics.Stopwatch.StartNew()
        let! reply = deps.Chat settings prompt ct
        deps.OnEvent (Replied clock.ElapsedMilliseconds)

        match extractJson reply |> Option.map (field "results") with
        | Some(:? JsonArray as results) when results.Count > 0 -> return [ for result in results -> normalise result ]
        | _ -> return raise (EngineError "The model's reply had no results.")
    }
