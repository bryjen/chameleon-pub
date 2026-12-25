module Chameleon.Server.Config

open System
open System.Globalization
open System.IO

open Giraffe
open Microsoft.AspNetCore.Http
open Microsoft.Extensions.Configuration


let private or_default (fallback: string) (value: string) =
    if String.IsNullOrWhiteSpace value then fallback else value

type AiConfig =
    { ChatEndpoint: string
      ApiKey: string
      ModelName: string }
with
    static member public From (config: IConfiguration) : AiConfig =
        { ApiKey = config["AI:AzureFoundry:ApiKey"]
          ChatEndpoint = config["AI:AzureFoundry:ChatEndpoint"]
          ModelName = config["AI:AzureFoundry:ChatModelDeploymentName"] }


/// The humanizer's settings (`Humanizer:*`). See docs/humanizer.md.
type HumanizerConfig =
    { /// The Foundry deployment the humanizer's LLM steps use. It must be served on Foundry's chat-completions
      /// endpoint (DeepSeek and GPT deployments are; Claude deployments are not). DeepSeek is what the humanizer's
      /// prompts and its temperature of 1.3 were tuned for.
      Model: string
      /// The engine for the translation hops that are not Google: "azure" (the default, Azure AI Translator on the
      /// Foundry resource), "deepl" (needs `DeepLApiKey`), "both" (the two take turns) or "google" (Google for
      /// every hop, as before). A switch for comparing them.
      Translator: string
      /// DeepL API key; empty leaves DeepL out whatever `Translator` says.
      DeepLApiKey: string
      /// Google Cloud Translation key for the hops Google takes. The GOOGLE_API_KEY environment variable overrides it.
      GoogleApiKey: string
      MaxParallel: int
      MaxAttempts: int }
with
    static member public From (config: IConfiguration) : HumanizerConfig =
        let int_or (fallback: int) (value: string) =
            match Int32.TryParse value with
            | true, n when n > 0 -> n
            | _ -> fallback
        { Model = config["Humanizer:Model"] |> or_default "DeepSeek-V3.2"
          Translator = (config["Humanizer:Translator"] |> or_default "azure").ToLowerInvariant()
          DeepLApiKey = config["Humanizer:DeepLApiKey"] |> or_default ""
          GoogleApiKey = config["Humanizer:GoogleApiKey"] |> or_default ""
          MaxParallel = config["Humanizer:MaxParallel"] |> int_or 3
          MaxAttempts = config["Humanizer:MaxAttempts"] |> int_or 3 }

/// The model the ATS check asks. The endpoint and key default to the Foundry ones; with neither, the check
/// reports the rule scores. The Foundry key is never a default for another host named by `Ats:BaseUrl`.
type AtsConfig =
    { Llm: global.Ats.Types.LlmSettings }
with
    static member public From (config: IConfiguration) : AtsConfig =
        let defaults = global.Ats.Types.LlmSettings.defaults
        let foundry = config["AI:AzureFoundry:ChatEndpoint"] |> or_default ""
        let foundry_url = if foundry = "" then "" else foundry.TrimEnd('/') + "/openai/v1"
        let base_url = config["Ats:BaseUrl"] |> or_default foundry_url
        // scheme, host and port: who receives the key
        let origin (url: string) =
            match Uri.TryCreate(url, UriKind.Absolute) with
            | true, uri -> Some(uri.GetLeftPart UriPartial.Authority)
            | _ -> None
        let default_key =
            if (origin base_url).IsSome && origin base_url = origin foundry_url then
                config["AI:AzureFoundry:ApiKey"] |> or_default ""
            else
                ""
        let float_or (fallback: float) (value: string) =
            match Double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture) with
            | true, number -> number
            | _ -> fallback
        { Llm =
            { defaults with
                Model = config["Ats:Model"] |> or_default defaults.Model
                BaseUrl = base_url
                ApiKey = config["Ats:ApiKey"] |> or_default default_key
                Temperature = config["Ats:Temperature"] |> float_or defaults.Temperature } }

/// `TexBin` empty means `latexmk` is found on PATH. `OutRoot` holds one folder per run;
/// it defaults to the temp folder, so set it to keep PDFs past a cleanup.
type LatexConfig =
    { TexBin: string
      OutRoot: string }
with
    static member public From (config: IConfiguration) : LatexConfig =
        { TexBin = config["Latex:TexBin"] |> or_default ""
          OutRoot = config["Latex:OutRoot"] |> or_default (Path.Combine(Path.GetTempPath(), "chameleon")) }

/// <inheritdoc/>
type HttpContext with
    member this.GetAiConfig() : AiConfig =
        AiConfig.From(this.GetService<IConfiguration>())

/// The version shown in the header badge, from `InstanceInfo:Version`. Set once at startup by `Program.configure`.
let mutable instance_version = "dev"

/// The repository the header's GitHub button links to, from `InstanceInfo:RepoUrl`. Set once at startup by `Program.configure`.
let mutable instance_repo_url = "https://github.com/example/chameleon"
