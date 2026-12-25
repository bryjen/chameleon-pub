/// Foundational LLM-AI related functionality.
module Chameleon.Server.Ai.Primitives

open System
open System.Collections.Generic
open System.Text.Json
open System.Text.Json.Nodes
open System.Text.Json.Serialization

open System.Threading
open System.Threading.Tasks
#nowarn "57" // the OpenAI Responses types are marked experimental

open System.ClientModel
open Anthropic
open Anthropic.Core
open OpenAI
open OpenAI.Responses
open FSharp.Control
open FSharp.Data.JsonSchema

open Chameleon.Common.Types
open Chameleon.Server.Config
open Microsoft.Agents.AI
open Microsoft.Extensions.AI


let json_options =
    JsonFSharpOptions.Default()
        .WithTypes(JsonFSharpTypes.Unions)
        .WithUnionInternalTag()
        .WithUnionTagName("kind")
        .WithUnionNamedFields()
        .WithUnionAllowUnorderedTag()
        .ToJsonSerializerOptions()
json_options.PropertyNamingPolicy <- JsonNamingPolicy.CamelCase
json_options.UnmappedMemberHandling <- JsonUnmappedMemberHandling.Skip
json_options.WriteIndented <- true

/// Streams a one-shot reply. `on_token` runs in stream order for each non-empty text chunk. The returned string is the full reply.
let perform_oneshot
        (ct: CancellationToken)
        (on_token: string -> unit)
        (chat_client: ChatClientAgent)
        (system_prompt: string)
        (input_payload: string)  // keep string, explicit typed deserialization can get messy, esp when mixing two types
        : Task<string> =
    task {
        let messages: ChatMessage list = [
                ChatMessage(ChatRole.System, system_prompt)
                ChatMessage(ChatRole.User, input_payload)
            ]
        
        let sb = System.Text.StringBuilder()
        for update in chat_client.RunStreamingAsync(messages, cancellationToken = ct) do
            let text = update.Text
            if not (String.IsNullOrEmpty text) then
                sb.Append(text) |> ignore
                on_token text
        return sb.ToString()
    }
    
    
   
/// NJsonSchema emits draft-04 `definitions` and `#/definitions/guid`. Anthropic only resolves `$defs` and rejects that ref.
/// Inline every `$ref`, drop keywords it does not accept, and restore PascalCase `kind` tags so they match JsonFSharp.
let private prepare_response_schema (schema_json: string) : string =
    let root = JsonNode.Parse(schema_json)
    let defs = Dictionary<string, JsonObject>()

    let rec index (pointer: string) (node: JsonNode) =
        match node with
        | :? JsonObject as o ->
            for key in [ "definitions"; "$defs" ] do
                match o[key] with
                | :? JsonObject as bag ->
                    for kv in bag do
                        let child = $"{pointer}/{key}/{kv.Key}"
                        match kv.Value with
                        | :? JsonObject as body -> defs[child] <- body
                        | _ -> ()
                        index child kv.Value
                | _ -> ()
            for kv in o do
                if kv.Key <> "definitions" && kv.Key <> "$defs" then
                    index $"{pointer}/{kv.Key}" kv.Value
        | :? JsonArray as a ->
            for i in 0 .. a.Count - 1 do
                index $"{pointer}/{i}" a[i]
        | _ -> ()

    let capitalize_tag (s: string) =
        if String.IsNullOrEmpty s || Char.IsUpper s[0] then s
        else string (Char.ToUpperInvariant s[0]) + s.Substring(1)

    let rec expand (stack: string list) (pointer: string) (node: JsonNode) : JsonNode =
        match node with
        | null -> JsonValue.Create(null :> obj)
        | :? JsonObject as o when o.ContainsKey("$ref") ->
            let ref = o["$ref"].GetValue<string>()
            if ref.EndsWith("/guid") || not (defs.ContainsKey ref) || List.contains ref stack then
                let inline_string = JsonObject()
                inline_string["type"] <- JsonValue.Create("string")
                inline_string
            else
                expand (ref :: stack) ref defs[ref]
        | :? JsonObject as o ->
            let is_guid (node: JsonNode) =
                match node with
                | :? JsonObject as schema when schema.ContainsKey("$ref") ->
                    schema["$ref"].GetValue<string>().EndsWith("/guid", StringComparison.Ordinal)
                | _ -> false
            let guid_props =
                match o["properties"] with
                | :? JsonObject as props ->
                    props
                    |> Seq.filter (fun kv -> is_guid kv.Value)
                    |> Seq.map _.Key
                    |> Set.ofSeq
                | _ -> Set.empty
            let next = JsonObject()
            for kv in o do
                match kv.Key with
                | "definitions" | "$defs" | "$schema" | "format" | "default" -> ()
                | key when key.StartsWith("x-", StringComparison.Ordinal) -> ()
                | "properties" when not guid_props.IsEmpty ->
                    let props = JsonObject()
                    for prop in kv.Value.AsObject() do
                        if not (guid_props.Contains prop.Key) then
                            props[prop.Key] <- expand stack $"{pointer}/properties/{prop.Key}" prop.Value
                    next["properties"] <- props
                | "required" when not guid_props.IsEmpty ->
                    let names = JsonArray()
                    for el in kv.Value.AsArray() do
                        match el with
                        | :? JsonValue as v when v.GetValueKind() = JsonValueKind.String && guid_props.Contains(v.GetValue<string>()) -> ()
                        | _ -> names.Add(el.DeepClone())
                    if names.Count > 0 then
                        next["required"] <- names
                | "enum" when pointer.EndsWith("/kind", StringComparison.Ordinal) ->
                    let tags = JsonArray()
                    for el in kv.Value.AsArray() do
                        match el with
                        | :? JsonValue as v when v.GetValueKind() = JsonValueKind.String ->
                            tags.Add(JsonValue.Create(capitalize_tag (v.GetValue<string>())))
                        | _ -> tags.Add(el.DeepClone())
                    next["enum"] <- tags
                | key ->
                    next[key] <- expand stack $"{pointer}/{key}" kv.Value
            next
        | :? JsonArray as a ->
            let next = JsonArray()
            for i in 0 .. a.Count - 1 do
                next.Add(expand stack $"{pointer}/{i}" a[i])
            next
        | other -> other.DeepClone()

    index "#" root
    expand [] "#" root |> _.ToJsonString()

/// Resolves the chat client for a model: Claude through the Anthropic route, GPT through the Responses API and
/// DeepSeek through chat completions (the route the humanizer uses), all on the same Foundry endpoint and key.
/// The model name is set per request, in the chat options; the chat completions client also takes it up front.
let private chat_client (config: AiConfig) (model: Model) : IChatClient =
    match model with
    | Sonnet5 ->
        let mutable anthropic_options = ClientOptions()
        anthropic_options.ApiKey <- config.ApiKey
        anthropic_options.BaseUrl <- $"{config.ChatEndpoint}anthropic/"
        new AnthropicClient(anthropic_options)
        |> _.AsIChatClient()
        |> _.AsBuilder()
        |> _.Build()
    | Gpt55 ->
        ResponsesClient(ApiKeyCredential(config.ApiKey), ResponsesClientOptions(Endpoint = Uri($"{config.ChatEndpoint}openai/v1")))
            .AsIChatClient()
    | DeepSeekV32 ->
        let endpoint = Uri(config.ChatEndpoint.TrimEnd('/') + "/openai/v1")
        OpenAI.Chat.ChatClient(Model.id model, ApiKeyCredential(config.ApiKey), OpenAIClientOptions(Endpoint = endpoint))
            .AsIChatClient()

/// Plain-text replies, no response schema.
let configure_text_client (config: AiConfig) (model: Model) : ChatClientAgent =
    let chat_options = ChatOptions()
    chat_options.ModelId <- Model.id model
    chat_options.MaxOutputTokens <- Nullable 8_192
    let agent_options = ChatClientAgentOptions()
    agent_options.Name <- "oneshot-text"
    agent_options.ChatOptions <- chat_options
    (chat_client config model).AsAIAgent(agent_options)

/// Structured replies shaped like `'a`.
let configure_chat_client_for<'a> (config: AiConfig) (model: Model) : ChatClientAgent =
    let base_chat_client = chat_client config model
    
    let json_options =
        JsonFSharpOptions.Default()
            .WithTypes(JsonFSharpTypes.Unions)
            .WithUnionInternalTag()
            .WithUnionTagName("kind")
            .WithUnionNamedFields()
            .WithUnionAllowUnorderedTag()
            .ToJsonSerializerOptions()
    json_options.PropertyNamingPolicy <- JsonNamingPolicy.CamelCase
    json_options.UnmappedMemberHandling <- JsonUnmappedMemberHandling.Skip
    json_options.WriteIndented <- true

    let schema = Generator.Create() typeof<'a> |> _.ToJson() |> prepare_response_schema

    let chat_options = ChatOptions()
    chat_options.ModelId <- Model.id model
    chat_options.MaxOutputTokens <- Nullable 16_384
    chat_options.ResponseFormat <-
        ChatResponseFormat.ForJsonSchema(
            JsonDocument.Parse(schema).RootElement,
            "Response",
            "Structured model response")

    let chat_client_agent_options = ChatClientAgentOptions()
    chat_client_agent_options.Name <- "oneshot"
    chat_client_agent_options.Description <- "oneshot model typeshit"
    chat_client_agent_options.ChatOptions <- chat_options
    base_chat_client.AsAIAgent(chat_client_agent_options)

    
    
module ResponseProcessing = 
    let strip_json_code_fence (text: string) =
        let mutable t = text.Trim()
        if t.StartsWith("```", StringComparison.Ordinal) then
            let nl = t.IndexOf('\n')
            if nl >= 0 then
                t <- t.Substring(nl + 1)
            let close = t.LastIndexOf("```", StringComparison.Ordinal)
            if close >= 0 then
                t <- t.Substring(0, close)
        t.Trim()
