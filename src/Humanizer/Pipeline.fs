/// The standard pipeline (`pipeline.py`): validation, the strength plan, the rewrites, and the translation hops.
///
/// Chain for each strength:
///   light:  EN -> ZH (rewrite) -> hop back to the target
///   medium: EN -> ZH -> JA (rewrites) -> intermediate -> target
///   strong: medium, then a longer translation tail: intermediate -> DE -> KO -> target
/// Hops alternate between Google and the configured second engines (Azure Translator, DeepL), counting back from
/// the target, so the last hop uses a second engine whenever one is configured.
module Humanizer.Pipeline

open System
open System.Diagnostics
open System.Text.Json.Nodes
open System.Threading
open System.Threading.Tasks
open Humanizer.Types
open Humanizer.Http
open Humanizer.Llm
open Humanizer.Rewrite
open Humanizer.Translators

let knownLanguages = set [ "en"; "zh"; "ja"; "ko"; "fr"; "de"; "es"; "pt"; "ru"; "ar"; "it"; "nl"; "fi" ]

/// The LLM rewrite languages, the translation pivots before the target, and the language code after the last rewrite.
let plan (strength: Strength) (intermediate: string) : string list * string list * string =
    match strength with
    | Light -> [ "中文" ], [], "zh"
    | Medium -> [ "中文"; "日语" ], [ intermediate ], "ja"
    | Strong -> [ "中文"; "日语" ], [ intermediate; "de"; "ko" ], "ja"

/// Azure spells Chinese with its script.
let azureCode (code: string) : string =
    if code = "zh" then "zh-Hans" else code

/// Google key: the environment (GOOGLE_API_KEY, then GOOGLE_TRANSLATE_API_KEY) wins over config.
let googleKey (deps: Deps) (settings: Settings) : string =
    deps.Env "GOOGLE_API_KEY"
    |> Option.orElse (deps.Env "GOOGLE_TRANSLATE_API_KEY")
    |> Option.defaultValue settings.GoogleApiKey

/// Azure endpoint and key: the environment (TRANSLATOR_ENDPOINT, TRANSLATOR_API_KEY) wins over config.
let azureTranslator (deps: Deps) (settings: Settings) : string * string =
    let endpoint = deps.Env "TRANSLATOR_ENDPOINT" |> Option.defaultValue settings.AzureEndpoint
    let key = deps.Env "TRANSLATOR_API_KEY" |> Option.defaultValue settings.AzureApiKey
    endpoint, key

/// DeepL key: DEEPL_API_KEY wins over config. Empty means DeepL is left out of the hop rotation.
let deeplKey (deps: Deps) (settings: Settings) : string =
    deps.Env "DEEPL_API_KEY" |> Option.defaultValue settings.DeepLApiKey

/// Built-in terms, the caller's terms, then the PROTECT_TERMS_JSON list the app sets from the resume. A malformed
/// list only means fewer protected terms.
let protectedTerms (deps: Deps) (protect: string list) : string list =
    let fromEnvironment =
        match deps.Env "PROTECT_TERMS_JSON" with
        | None -> []
        | Some raw ->
            try
                match JsonNode.Parse raw with
                | :? JsonArray as array ->
                    [ for item in array ->
                          match asText item with
                          | Some text -> text
                          | None -> item.ToJsonString() ]
                | :? JsonObject as dict -> [ for pair in dict -> pair.Key ]
                | _ -> []
            with _ ->
                []
    defaultProtected @ protect @ fromEnvironment

/// Config checks that run before any paid call. Every problem is collected and raised together.
let validate (deps: Deps) (settings: Settings) : unit =
    let errors = ResizeArray<string>()
    if googleKey deps settings = "" then
        errors.Add
            "api_keys.google_api_key is empty (required for Steps 3-4 — enable Cloud Translation API in Google Cloud and create an API key)"
    if not (knownLanguages.Contains settings.IntermediateLang) then
        let known = String.Join(", ", knownLanguages |> Set.toList)
        errors.Add
            $"pipeline.intermediate_lang='{settings.IntermediateLang}' is not a recognized language code (known: {known})"
    if errors.Count > 0 then
        raise (ConfigError("Pipeline config validation failed:\n  - " + String.Join("\n  - ", errors)))

/// Runs the pipeline on one text. `protect` adds terms the engines must leave alone (on top of the built-ins and
/// PROTECT_TERMS_JSON).
let run
    (deps: Deps)
    (ct: CancellationToken)
    (settings: Settings)
    (text: string)
    (target: string)
    (strength: Strength)
    (protect: string list)
    : Task<RunResult> =
    task {
        let llm = resolve deps settings
        validate deps settings

        let googleApiKey = googleKey deps settings
        let azureEndpoint, azureKey = azureTranslator deps settings
        let deeplApiKey = deeplKey deps settings
        let terms = protectedTerms deps protect

        let llmLanguages, pivots, rewriteCode = plan strength settings.IntermediateLang

        let clock = Stopwatch.StartNew()
        let steps = ResizeArray<Step>()
        let started (engine: Engine) (direction: string) : Stopwatch =
            deps.OnEvent (StepStarted(engine, direction))
            Stopwatch.StartNew()

        let record (engine: Engine) (direction: string) (output: string) (elapsed: Stopwatch) =
            let step =
                { Index = steps.Count + 1
                  Engine = engine
                  Direction = direction
                  Output = output
                  Length = Strings.codePoints output }
            steps.Add step
            deps.OnEvent (StepFinished(step, elapsed.ElapsedMilliseconds))

        // LLM rewrites. The second one carries the first round as history, with the original text as its input.
        let mutable current = text
        for index, language in List.indexed llmLanguages do
            let history =
                if index = 0 then None
                else Some { Input = text; Output = current }
            let engine = Chat llm.DisplayName
            let direction = $"→ {language} ({language}改写)"
            let elapsed = started engine direction
            let! output = rewrite deps ct llm current language history
            record engine direction output elapsed
            current <- output

        // Translation hops. The second engines that are configured take turns with Google, counting back from
        // the target: an even distance from the end uses a second engine.
        let targets = pivots @ [ target ]
        let secondEngines =
            [ if azureEndpoint <> "" && azureKey <> "" then yield AzureTranslator
              if deeplApiKey <> "" then yield DeepL ]

        let mutable source = rewriteCode
        for index, hopTarget in List.indexed targets do
            let fromEnd = targets.Length - 1 - index
            let engine =
                if not secondEngines.IsEmpty && fromEnd % 2 = 0 then
                    secondEngines[(fromEnd / 2) % secondEngines.Length]
                else
                    Google

            let direction = $"{source.ToUpperInvariant()} → {hopTarget.ToUpperInvariant()} (翻译)"
            let elapsed = started engine direction
            let! translated =
                match engine with
                | Google -> Translators.google deps ct googleApiKey source hopTarget current
                | AzureTranslator ->
                    Translators.azure deps ct azureKey azureEndpoint (azureCode source) (azureCode hopTarget) terms current
                | DeepL -> Translators.deepl deps ct deeplApiKey source hopTarget terms current
                | Chat _ -> raise (EngineError "An LLM is not a translation hop")

            record engine direction translated elapsed
            current <- translated
            source <- hopTarget

        return
            { Text = current
              Steps = List.ofSeq steps
              ElapsedMs = clock.ElapsedMilliseconds }
    }
