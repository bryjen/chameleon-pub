/// The default chat call: one user message to an OpenAI-compatible endpoint, asking for JSON. No retries: a failed
/// call falls back to the rules.
module Ats.Llm

open System
open System.Net.Http
open System.Net.Http.Headers
open System.Text
open System.Text.Json.Nodes
open System.Threading
open Ats.Types

// these take only their default sampling, and no max_tokens
let private reasoningPrefixes = [ "gpt-5"; "o1"; "o3"; "o4" ]

let private endpoint (baseUrl: string) : string =
    let trimmed = baseUrl.TrimEnd('/')
    if trimmed.EndsWith("/chat/completions", StringComparison.Ordinal) then trimmed
    else trimmed + "/chat/completions"

let private payload (settings: LlmSettings) (prompt: string) : JsonObject =
    let message = JsonObject()
    message["role"] <- JsonValue.Create "user"
    message["content"] <- JsonValue.Create prompt

    let body = JsonObject()
    body["model"] <- JsonValue.Create settings.Model
    body["messages"] <- JsonArray(message)

    let reasoning =
        reasoningPrefixes
        |> List.exists (fun prefix -> settings.Model.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))

    if not reasoning then
        body["temperature"] <- JsonValue.Create settings.Temperature
        body["top_p"] <- JsonValue.Create 0.85
        body["max_tokens"] <- JsonValue.Create settings.MaxTokens

    let format = JsonObject()
    format["type"] <- JsonValue.Create "json_object"
    body["response_format"] <- format
    body

let private member' (name: string) (node: JsonNode) : JsonNode =
    match node with
    | :? JsonObject as fields -> fields[name]
    | _ -> null

let private content (reply: string) : string =
    let choice =
        match member' "choices" (JsonNode.Parse reply) with
        | :? JsonArray as choices when choices.Count > 0 -> choices[0]
        | _ -> null

    if member' "finish_reason" choice |> string = "length" then
        raise (EngineError "The model's reply hit the token cap; discarded.")

    match member' "content" (member' "message" choice) with
    | :? JsonValue as value when value.GetValueKind() = Text.Json.JsonValueKind.String -> value.GetValue<string>()
    | _ -> raise (EngineError "The model's reply carried no text.")

/// `http` must not have a shorter timeout of its own than the settings ask for.
let openAiCompatible (http: HttpClient) : Chat =
    fun settings prompt ct ->
        task {
            if String.IsNullOrWhiteSpace settings.BaseUrl || String.IsNullOrWhiteSpace settings.ApiKey then
                raise (EngineError "No chat endpoint or API key is configured.")

            use timeout = CancellationTokenSource.CreateLinkedTokenSource ct
            timeout.CancelAfter settings.Timeout

            use request = new HttpRequestMessage(HttpMethod.Post, endpoint settings.BaseUrl)
            request.Headers.Authorization <- AuthenticationHeaderValue("Bearer", settings.ApiKey)
            request.Content <-
                new StringContent((payload settings prompt).ToJsonString(), Encoding.UTF8, "application/json")

            use! response = http.SendAsync(request, timeout.Token)
            response.EnsureSuccessStatusCode() |> ignore
            let! reply = response.Content.ReadAsStringAsync timeout.Token
            return content reply
        }
