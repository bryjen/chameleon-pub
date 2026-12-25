/// Types the humanizer takes in and hands back: strength, engines, steps, results, settings, the outside world
/// (`Deps`), and the two errors a run can raise.
module Humanizer.Types

open System
open System.Net.Http
open System.Threading
open System.Threading.Tasks

/// A config that cannot run: a missing key, an unknown provider or strength, a bad language code.
exception ConfigError of string

/// An engine answered in a way the pipeline cannot use, or a reply was cut off.
exception EngineError of string

/// How far the text travels. See `Pipeline.plan` for what each one runs.
type Strength =
    | Light
    | Medium
    | Strong

module Strength =
    let parse (text: string) : Strength =
        match text with
        | "light" -> Light
        | "medium" -> Medium
        | "strong" -> Strong
        | other -> raise (ConfigError $"Unknown strength {other}; expected one of light, medium, strong")

/// Who did a step. `Chat` carries the provider's display name.
type Engine =
    | Chat of name: string
    | Google
    | AzureTranslator
    | DeepL

module Engine =
    let label (engine: Engine) : string =
        match engine with
        | Chat name -> name
        | Google -> "Google"
        | AzureTranslator -> "Azure Translator"
        | DeepL -> "DeepL"

/// One stage of a run. `Index` is 1-based. `Length` counts code points.
type Step =
    { Index: int
      Engine: Engine
      Direction: string
      Output: string
      Length: int }

/// What a run hands back. `ElapsedMs` is wall-clock time and is not part of parity.
type RunResult =
    { Text: string
      Steps: Step list
      ElapsedMs: int64 }

/// The `[llm]` section, plus the `[pipeline]` and `[translator]` keys it falls back to. Empty string means "not set",
/// as an absent or empty TOML value does.
type LlmSettings =
    { ProviderName: string
      BaseUrlOverride: string
      ModelOverride: string
      TemperatureOverride: float option
      HttpReferer: string
      AppTitle: string }

/// Everything a run takes from config. The environment is read at run time (see `Deps.Env`).
type Settings =
    { Llm: LlmSettings
      /// `[pipeline].model`: the fallback model when `[llm]` has none.
      PipelineModel: string
      /// `[pipeline].temperature`: the fallback temperature when `[llm]` has none.
      PipelineTemperature: float option
      /// `api_keys.<field>`, keyed by the field name (for example `deepseek_api_key`).
      ApiKeys: Map<string, string>
      /// Language code for the cross-engine hop (the app passes "fi").
      IntermediateLang: string
      /// `api_keys.google_api_key`. The GOOGLE_API_KEY environment variable overrides it.
      GoogleApiKey: string
      /// `[translator].azure_endpoint`. The TRANSLATOR_ENDPOINT environment variable overrides it.
      AzureEndpoint: string
      /// `api_keys.azure_translator_key`. TRANSLATOR_API_KEY overrides it.
      AzureApiKey: string
      /// `api_keys.deepl_key`. DEEPL_API_KEY overrides it.
      DeepLApiKey: string }

/// What a run tells its caller while it is still going.
type RunEvent =
    | StepStarted of engine: Engine * direction: string
    | StepFinished of step: Step * elapsedMs: int64
    /// A call failed and will be tried again after `delay`; `attempt` is the try about to be made.
    | Retrying of attempt: int * attempts: int * delay: TimeSpan * reason: string

/// What a run reaches outside itself. Tests replace these; the server uses the real HTTP client, the process
/// environment and `Task.Delay`, and listens to the events.
type Deps =
    { Http: HttpClient
      Env: string -> string option
      Delay: TimeSpan -> CancellationToken -> Task
      /// Called from whatever thread the run is on.
      OnEvent: RunEvent -> unit }

module Deps =
    /// An environment variable that is set and not empty, or None.
    let fromEnvironment (http: HttpClient) : Deps =
        { Http = http
          Env =
            fun name ->
                match Environment.GetEnvironmentVariable name with
                | null
                | "" -> None
                | value -> Some value
          Delay = fun delay ct -> Task.Delay(delay, ct)
          OnEvent = ignore }

module Strings =
    /// Length in code points, not UTF-16 units.
    let codePoints (text: string) : int = text.EnumerateRunes() |> Seq.length
