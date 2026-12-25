/// The OpenAI-compatible chat client and the config resolution in front of it (`llm_client.py`).
/// Ported providers: Foundry and DeepSeek for the app, OpenRouter for experiments. LiteLLM, Atlas Cloud and
/// OrcaRouter are not ported.
module Humanizer.Llm

open System
open System.Threading
open System.Threading.Tasks
open System.Text.Json.Nodes
open Humanizer.Types
open Humanizer.Http

type ProviderDefaults =
    { DefaultBaseUrl: string
      DefaultModel: string
      KeyField: string
      Label: string }

let providers: Map<string, ProviderDefaults> =
    Map.ofList
        [ "deepseek",
          { DefaultBaseUrl = "https://api.deepseek.com"
            DefaultModel = "deepseek-chat"
            KeyField = "deepseek_api_key"
            Label = "DeepSeek" }
          "openrouter",
          { DefaultBaseUrl = "https://openrouter.ai/api/v1"
            DefaultModel = "deepseek/deepseek-chat"
            KeyField = "openrouter_api_key"
            Label = "OpenRouter" }
          "foundry",
          { DefaultBaseUrl = ""
            DefaultModel = "DeepSeek-V3.2"
            KeyField = "foundry_api_key"
            Label = "Azure AI Foundry" } ]

let defaultProvider = "deepseek"

/// The settings a run actually uses, after the environment has had its say.
type Resolved =
    { Provider: string
      DisplayName: string
      BaseUrl: string
      Model: string
      Temperature: float
      ApiKey: string
      /// Empty when none are set.
      ExtraHeaders: (string * string) list }

let private nonEmpty (value: string) : string option =
    if String.IsNullOrEmpty value then None else Some value

/// The provider's chat endpoint: the base URL with `/chat/completions` on the end, once.
let normalizeUrl (baseUrl: string) : string =
    let trimmed = baseUrl.TrimEnd('/')
    if trimmed.EndsWith("/chat/completions", StringComparison.Ordinal) then trimmed
    else trimmed + "/chat/completions"

/// Config merged with the environment, in the same precedence as `resolve_llm_config`: the environment wins
/// over config for the provider, base URL, model and key.
let resolve (deps: Deps) (settings: Settings) : Resolved =
    let llm = settings.Llm
    let env = deps.Env

    let provider =
        env "LLM_PROVIDER" |> Option.orElse (nonEmpty llm.ProviderName) |> Option.defaultValue defaultProvider

    let defaults =
        match providers.TryFind provider with
        | Some found -> found
        | None ->
            let supported = String.Join(", ", providers.Keys |> Seq.sort)
            raise (ConfigError $"Unsupported LLM provider: '{provider}'. Supported: {supported}")

    let baseUrl =
        env "LLM_BASE_URL"
        |> Option.orElse (nonEmpty llm.BaseUrlOverride)
        |> Option.defaultValue defaults.DefaultBaseUrl

    let model =
        env "LLM_MODEL"
        |> Option.orElse (nonEmpty llm.ModelOverride |> Option.orElse (nonEmpty settings.PipelineModel))
        |> Option.defaultValue defaults.DefaultModel

    let temperature =
        llm.TemperatureOverride
        |> Option.orElse settings.PipelineTemperature
        |> Option.defaultValue 1.1

    let configKey =
        settings.ApiKeys |> Map.tryFind defaults.KeyField |> Option.defaultValue ""

    let providerKey =
        match provider with
        | "openrouter" -> env "OPENROUTER_API_KEY"
        | "deepseek" -> env "DEEPSEEK_API_KEY"
        | "foundry" -> env "FOUNDRY_API_KEY"
        | _ -> None

    let apiKey =
        env "LLM_API_KEY" |> Option.orElse providerKey |> Option.defaultValue configKey

    if provider = "foundry" && baseUrl = "" then
        raise (
            ConfigError
                "Provider 'foundry' needs a base URL: set llm.base_url in config or the LLM_BASE_URL env var (https://<resource>.services.ai.azure.com/openai/v1)."
        )

    if apiKey = "" then
        raise (
            ConfigError
                $"Missing API key for provider '{provider}'. Set api_keys.{defaults.KeyField} in config or LLM_API_KEY env var."
        )

    let headers =
        [ if llm.HttpReferer <> "" then yield "HTTP-Referer", llm.HttpReferer
          if llm.AppTitle <> "" then yield "X-Title", llm.AppTitle ]

    { Provider = provider
      DisplayName = defaults.Label
      BaseUrl = baseUrl
      Model = model
      Temperature = temperature
      ApiKey = apiKey
      ExtraHeaders = headers }

type Message = { Role: string; Content: string }

type ChatRequest =
    { ApiKey: string
      BaseUrl: string
      Model: string
      Temperature: float
      ExtraHeaders: (string * string) list
      /// The reply cap. A reply that stops for this reason is an error, not a half text.
      MaxTokens: int option
      Messages: Message list }

/// Reasoning models take only the default temperature and no max_tokens-style sampling, so those are not sent.
let private reasoningPrefixes = [ "gpt-5"; "o1"; "o3"; "o4" ]

/// One chat completion. Returns the reply text, trimmed.
let chat (deps: Deps) (ct: CancellationToken) (request: ChatRequest) : Task<string> =
    task {
        if request.ApiKey = "" then
            raise (ConfigError "API key is required for LLM chat completions.")

        let url = normalizeUrl request.BaseUrl
        let headers = ("Authorization", "Bearer " + request.ApiKey) :: request.ExtraHeaders

        let messages =
            jarr
                [ for message in request.Messages ->
                      jobj [ "role", jstr message.Role; "content", jstr message.Content ] :> JsonNode ]

        let isReasoning =
            reasoningPrefixes
            |> List.exists (fun prefix -> request.Model.ToLowerInvariant().StartsWith(prefix, StringComparison.Ordinal))

        let payload = jobj [ "model", jstr request.Model; "messages", messages :> JsonNode ]

        if not isReasoning then
            payload["temperature"] <- jnum request.Temperature
            match request.MaxTokens with
            | Some cap -> payload["max_tokens"] <- jint cap
            | None -> ()

        let call () =
            task {
                let! reply = postJson deps ct 120 url [] headers payload
                let choice =
                    reply
                    |> child "choices"
                    |> Option.bind (element 0)
                    |> Option.defaultWith (fun () -> raise (EngineError $"Unexpected chat response: {reply.ToJsonString()}"))
                let content =
                    choice
                    |> child "message"
                    |> Option.bind (child "content")
                    |> Option.bind asText
                    |> Option.defaultWith (fun () -> raise (EngineError $"Unexpected chat response: {reply.ToJsonString()}"))
                let finishReason = choice |> child "finish_reason" |> Option.bind asText
                return content.Trim(), finishReason
            }

        let! content, finishReason = withRetry deps ct call

        if request.MaxTokens.IsSome && finishReason = Some "length" then
            raise (
                EngineError
                    $"The model's reply hit the {request.MaxTokens.Value}-token cap (a runaway rewrite); discarded."
            )

        return content
    }
