/// Test doubles: a recording HTTP handler that answers in place of the engines, the settings mapping that reads the
/// fixtures' config, and the fixture loader.
module Humanizer.Tests.Fakes

open System
open System.IO
open System.Net
open System.Net.Http
open System.Text
open System.Text.Json.Nodes
open System.Threading
open System.Threading.Tasks
open Humanizer.Types
open Humanizer.Http

/// Each engine answers with its own name and the text it was given.
/// The string a node holds.
let getText (node: JsonNode) : string = node.GetValue<string>()

let reply (url: string) (payload: JsonNode) : HttpStatusCode * JsonNode =
    let ok (body: JsonNode) : HttpStatusCode * JsonNode = (HttpStatusCode.OK, body)

    if url.EndsWith("/chat/completions", StringComparison.Ordinal) then
        let messages = payload["messages"].AsArray()
        let last = getText (messages[messages.Count - 1]["content"])
        let choice = jobj [ "message", (jobj [ "content", jstr ("LLM<" + last + ">") ] :> JsonNode); "finish_reason", jstr "stop" ]
        ok (jobj [ "choices", (jarr [ (choice :> JsonNode) ] :> JsonNode) ] :> JsonNode)
    elif url.Contains("googleapis.com", StringComparison.Ordinal) then
        let translated = jobj [ "translatedText", jstr ("G<" + getText (payload["q"]) + ">") ]
        let data = jobj [ "translations", (jarr [ (translated :> JsonNode) ] :> JsonNode) ]
        ok (jobj [ "data", (data :> JsonNode) ] :> JsonNode)
    elif url.EndsWith("/translator/text/v3.0/translate", StringComparison.Ordinal) then
        let translated = jobj [ "text", jstr ("A<" + getText (payload[0]["Text"]) + ">") ]
        let entry = jobj [ "translations", (jarr [ (translated :> JsonNode) ] :> JsonNode) ]
        ok (jarr [ (entry :> JsonNode) ] :> JsonNode)
    elif url.EndsWith("/v2/translate", StringComparison.Ordinal) then
        let translated = jobj [ "text", jstr ("D<" + getText (payload["text"][0]) + ">") ]
        ok (jobj [ "translations", (jarr [ (translated :> JsonNode) ] :> JsonNode) ] :> JsonNode)
    else
        failwithf "no fake for %s" url

/// Records every request in the same shape the fixtures use (url, params, headers without Content-Type, json), and
/// answers with `respond`.
type Handler(respond: string -> JsonNode -> HttpStatusCode * JsonNode) =
    inherit HttpMessageHandler()
    let calls = ResizeArray<JsonNode>()

    member _.Calls = calls

    member _.Record(request: HttpRequestMessage) : JsonNode =
        let url = request.RequestUri.GetLeftPart(UriPartial.Path)
        let query = request.RequestUri.Query.TrimStart('?')
        let parameters = JsonObject()
        if query <> "" then
            for pair in query.Split('&') do
                let parts = pair.Split('=', 2)
                parameters[Uri.UnescapeDataString parts[0]] <- jstr (Uri.UnescapeDataString parts[1])
        let headers = JsonObject()
        for header in request.Headers do
            headers[header.Key] <- jstr (Seq.head header.Value)
        let body = JsonNode.Parse(request.Content.ReadAsStringAsync().Result)
        jobj [ "url", jstr url; "params", parameters :> JsonNode; "headers", headers :> JsonNode; "json", body ] :> JsonNode

    override this.SendAsync(request: HttpRequestMessage, _ct: CancellationToken) : Task<HttpResponseMessage> =
        let recorded = this.Record request
        calls.Add recorded
        let url = recorded["url"].GetValue<string>()
        let status, body = respond url (recorded["json"])
        let response = new HttpResponseMessage(status)
        response.Content <- new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json")
        Task.FromResult response

/// Deps for a test: the handler's HTTP client, the given environment, and a delay that records instead of waiting.
let deps (handler: Handler) (env: (string * string) list) (delays: ResizeArray<TimeSpan>) : Deps =
    let values = env |> Map.ofList
    { Http = new HttpClient(handler)
      Env =
        fun name ->
            match values.TryFind name with
            | Some value when value <> "" -> Some value
            | _ -> None
      Delay =
        fun delay _ ->
            delays.Add delay
            Task.CompletedTask
      OnEvent = ignore }

/// Reads a fixture file into an array of cases.
let fixture (name: string) : JsonArray =
    let path = Path.Combine(AppContext.BaseDirectory, "fixtures", name + ".json")
    JsonNode.Parse(File.ReadAllText(path, Encoding.UTF8)).AsArray()

let private text (node: JsonNode) (key: string) : string =
    child key node |> Option.bind asText |> Option.defaultValue ""

let private number (node: JsonNode) (key: string) : float option =
    child key node
    |> Option.bind (fun value ->
        match value with
        | :? JsonValue as v ->
            match v.TryGetValue<float>() with
            | true, number -> Some number
            | _ -> None
        | _ -> None)

/// The fixture's TOML-shaped config, read into the port's settings (the same mapping the server will do).
let settingsOf (config: JsonNode) : Settings =
    let section name = child name config |> Option.defaultValue (JsonObject() :> JsonNode)
    let llm = section "llm"
    let pipeline = section "pipeline"
    let keys = section "api_keys"
    let translator = section "translator"
    let apiKeys =
        match keys with
        | :? JsonObject as o ->
            [ for pair in o -> pair.Key, (asText pair.Value |> Option.defaultValue "") ] |> Map.ofList
        | _ -> Map.empty
    { Llm =
        { ProviderName = text llm "provider"
          BaseUrlOverride = text llm "base_url"
          ModelOverride = text llm "model"
          TemperatureOverride = number llm "temperature"
          HttpReferer = text llm "http_referer"
          AppTitle = text llm "app_title" }
      PipelineModel = text pipeline "model"
      PipelineTemperature = number pipeline "temperature"
      ApiKeys = apiKeys
      IntermediateLang = (match text pipeline "intermediate_lang" with | "" -> "fi" | code -> code)
      GoogleApiKey = text keys "google_api_key"
      AzureEndpoint = text translator "azure_endpoint"
      AzureApiKey = text keys "azure_translator_key"
      DeepLApiKey = text keys "deepl_key" }

/// The env values a fixture sets (empty values count as unset).
let envOf (case: JsonNode) : (string * string) list =
    match child "env" case with
    | Some (:? JsonObject as o) -> [ for pair in o -> pair.Key, (asText pair.Value |> Option.defaultValue "") ]
    | _ -> []

/// Object keys sorted, so two objects compare regardless of the order their properties were written in.
let rec sortKeys (node: JsonNode) : JsonNode =
    match node with
    | null -> null
    | :? JsonObject as o ->
        let sorted = JsonObject()
        for key in o |> Seq.map (fun pair -> pair.Key) |> Seq.sort |> List.ofSeq do
            sorted[key] <- sortKeys o[key]
        sorted :> JsonNode
    | :? JsonArray as a ->
        let copy = JsonArray()
        for item in a do
            copy.Add(sortKeys item)
        copy :> JsonNode
    | _ -> JsonNode.Parse(node.ToJsonString())

/// Compact JSON for comparison: null as "null", keys sorted, so a mismatch prints the same way on both sides.
let canonical (node: JsonNode) : string =
    if isNull node then "null" else (sortKeys node).ToJsonString()

/// Describes an exception the way the fixtures do: its kind and message.
let errorOf (error: exn) : JsonNode =
    let kind, message =
        match error with
        | ConfigError message -> "ConfigError", message
        | EngineError message -> "EngineError", message
        | other -> other.GetType().Name, other.Message
    jobj [ "kind", jstr kind; "message", jstr message ] :> JsonNode
