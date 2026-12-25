/// Behaviour the fixtures do not reach: retry and backoff, failures that must not be retried, the length cut-off,
/// DeepL's free-plan host, malformed replies, and the strength and provider errors.
module Humanizer.Tests.UnitTests

open System
open System.Net
open System.Net.Http
open System.Text.Json.Nodes
open System.Threading
open NUnit.Framework
open Humanizer.Types
open Humanizer.Http
open Humanizer.Tests.Fakes

/// The exception a run raised, or null when it did not raise.
let private failureOf (run: unit -> unit) : exn =
    try
        run ()
        null
    with error ->
        error

let private awaitUnit (task: System.Threading.Tasks.Task<'T>) : unit =
    task.GetAwaiter().GetResult() |> ignore

let private googleCall (handler: Handler) (delays: ResizeArray<TimeSpan>) (text: string) : string =
    (Humanizer.Translators.google (deps handler [] delays) CancellationToken.None "key" "ja" "fi" text)
        .GetAwaiter()
        .GetResult()

/// The delays as seconds, comma-separated, so a test can compare them as one string.
let private delaysText (delays: ResizeArray<TimeSpan>) : string =
    delays |> Seq.map (fun t -> string t.TotalSeconds) |> String.concat ","

let private chatRequest (maxTokens: int option) : Humanizer.Llm.ChatRequest =
    { ApiKey = "key"
      BaseUrl = "https://example.test/v1"
      Model = "deepseek-chat"
      Temperature = 1.1
      ExtraHeaders = []
      MaxTokens = maxTokens
      Messages = [ { Role = "user"; Content = "hi" } ] }

[<TestFixture>]
type Behaviour() =

    [<Test>]
    member _.TransientFailureIsRetriedOnceAfterOneSecond() =
        let delays = ResizeArray<TimeSpan>()
        let calls = ref 0
        let handler =
            Handler(fun url payload ->
                calls.Value <- calls.Value + 1
                if calls.Value = 1 then (HttpStatusCode.ServiceUnavailable, (JsonObject() :> JsonNode))
                else reply url payload)
        let text = googleCall handler delays "Hello."
        Assert.That(text, Is.EqualTo "G<Hello.>")
        Assert.That(handler.Calls.Count, Is.EqualTo 2)
        Assert.That(delaysText delays, Is.EqualTo "1")

    [<Test>]
    member _.GivesUpAfterFourAttemptsWithDoublingBackoff() =
        let delays = ResizeArray<TimeSpan>()
        let handler = Handler(fun _ _ -> HttpStatusCode.TooManyRequests, (JsonObject() :> JsonNode))
        let error = failureOf (fun () -> googleCall handler delays "x" |> ignore)
        match error with
        | :? HttpRequestException as http ->
            Assert.That(http.StatusCode.Value, Is.EqualTo HttpStatusCode.TooManyRequests)
        | other -> Assert.Fail(sprintf "expected HttpRequestException, got %A" other)
        Assert.That(handler.Calls.Count, Is.EqualTo 4)
        Assert.That(delaysText delays, Is.EqualTo "1,2,4")

    [<Test>]
    member _.ClientErrorIsNotRetried() =
        let delays = ResizeArray<TimeSpan>()
        let handler = Handler(fun _ _ -> HttpStatusCode.Unauthorized, (JsonObject() :> JsonNode))
        let error = failureOf (fun () -> googleCall handler delays "x" |> ignore)
        match error with
        | :? HttpRequestException as http ->
            Assert.That(http.StatusCode.Value, Is.EqualTo HttpStatusCode.Unauthorized)
        | other -> Assert.Fail(sprintf "expected HttpRequestException, got %A" other)
        Assert.That(handler.Calls.Count, Is.EqualTo 1)
        Assert.That(delays, Is.Empty)

    [<Test>]
    member _.ReplyCutOffAtTheTokenCapIsAnEngineError() =
        let handler =
            Handler(fun url payload ->
                if url.EndsWith("/chat/completions", StringComparison.Ordinal) then
                    let choice =
                        jobj
                            [ "message", jobj [ "content", jstr "half a sen" ] :> JsonNode
                              "finish_reason", jstr "length" ]
                    (HttpStatusCode.OK, (jobj [ "choices", jarr [ choice :> JsonNode ] ] :> JsonNode))
                else
                    reply url payload)
        let error =
            failureOf (fun () ->
                Humanizer.Llm.chat (deps handler [] (ResizeArray())) CancellationToken.None (chatRequest (Some 10))
                |> awaitUnit)
        match error with
        | EngineError message -> Assert.That(message, Does.Contain "hit the 10-token cap")
        | other -> Assert.Fail(sprintf "expected EngineError, got %A" other)

    [<Test>]
    member _.CapAbsentMeansTheReplyIsKeptWhateverItsFinishReason() =
        let handler =
            Handler(fun _ _ ->
                let choice =
                    jobj
                        [ "message", jobj [ "content", jstr "  whole text  " ] :> JsonNode
                          "finish_reason", jstr "length" ]
                HttpStatusCode.OK, (jobj [ "choices", jarr [ choice :> JsonNode ] ] :> JsonNode))
        let text =
            Humanizer.Llm.chat (deps handler [] (ResizeArray())) CancellationToken.None (chatRequest None)
            |> fun task -> task.GetAwaiter().GetResult()
        Assert.That(text, Is.EqualTo "whole text")

    [<Test>]
    member _.DeepLFreePlanKeyUsesTheFreeHost() =
        let handler = Handler(reply)
        let text =
            Humanizer.Translators.deepl (deps handler [] (ResizeArray())) CancellationToken.None "key:fx" "en" "fi" [] "Hi."
            |> fun task -> task.GetAwaiter().GetResult()
        Assert.That(text, Is.EqualTo "D<Hi.>")
        let url = getText (handler.Calls[0]["url"])
        Assert.That(url, Is.EqualTo "https://api-free.deepl.com/v2/translate")

    [<Test>]
    member _.MalformedGoogleReplyIsAnEngineError() =
        let handler = Handler(fun _ _ -> HttpStatusCode.OK, (jobj [ "data", JsonObject() :> JsonNode ] :> JsonNode))
        let error = failureOf (fun () -> googleCall handler (ResizeArray()) "x" |> ignore)
        match error with
        | EngineError message -> Assert.That(message, Does.StartWith "Unexpected Google Translate response")
        | other -> Assert.Fail(sprintf "expected EngineError, got %A" other)

    [<Test>]
    member _.GoogleEntitiesAreDecoded() =
        let handler =
            Handler(fun _ _ ->
                HttpStatusCode.OK,
                (jobj [ "data", jobj [ "translations", jarr [ jobj [ "translatedText", jstr "Tom &amp; Jerry" ] :> JsonNode ] :> JsonNode ] :> JsonNode ] :> JsonNode))
        let text = googleCall handler (ResizeArray()) "x"
        Assert.That(text, Is.EqualTo "Tom & Jerry")

    [<Test>]
    member _.UnsupportedProviderIsAConfigError() =
        let settings =
            { Llm =
                { ProviderName = "litellm"
                  BaseUrlOverride = ""
                  ModelOverride = ""
                  TemperatureOverride = None
                  HttpReferer = ""
                  AppTitle = "" }
              PipelineModel = ""
              PipelineTemperature = None
              ApiKeys = Map.empty
              IntermediateLang = "fi"
              GoogleApiKey = ""
              AzureEndpoint = ""
              AzureApiKey = ""
              DeepLApiKey = "" }
        let error = failureOf (fun () -> Humanizer.Llm.resolve (deps (Handler(reply)) [] (ResizeArray())) settings |> ignore)
        match error with
        | ConfigError message -> Assert.That(message, Does.StartWith "Unsupported LLM provider: 'litellm'")
        | other -> Assert.Fail(sprintf "expected ConfigError, got %A" other)

    [<Test>]
    member _.UnknownStrengthIsAConfigError() =
        let error = failureOf (fun () -> Strength.parse "extreme" |> ignore)
        match error with
        | ConfigError message -> Assert.That(message, Does.Contain "Unknown strength extreme")
        | other -> Assert.Fail(sprintf "expected ConfigError, got %A" other)

    [<Test>]
    member _.EnvironmentEmptyValueCountsAsUnset() =
        let env = (deps (Handler(reply)) [ "GOOGLE_API_KEY", "" ] (ResizeArray()))
        Assert.That(env.Env "GOOGLE_API_KEY", Is.EqualTo None)

[<TestFixture>]
type Events() =
    [<Test>]
    member _.``a run reports each step as it starts and as it finishes``() =
        let case = (fixture "pipeline").[0]
        let settings = settingsOf (child "config" case).Value
        let events = ResizeArray<RunEvent>()
        let deps = { deps (Handler(reply)) [] (ResizeArray()) with OnEvent = events.Add }

        let result =
            (Humanizer.Pipeline.run deps CancellationToken.None settings "Hello there." "en" Strength.Medium [])
                .GetAwaiter()
                .GetResult()

        let seen =
            [ for event in events do
                match event with
                | StepStarted(engine, direction) -> yield $"start {Engine.label engine} {direction}"
                | StepFinished(step, _) -> yield $"finish {Engine.label step.Engine} {step.Direction}"
                | Retrying _ -> yield "retry" ]
        let expected =
            result.Steps
            |> List.collect (fun step ->
                let name = $"{Engine.label step.Engine} {step.Direction}"
                [ $"start {name}"; $"finish {name}" ])
        Assert.That(result.Steps.Length, Is.GreaterThan 1)
        Assert.That(String.concat "\n" seen, Is.EqualTo(String.concat "\n" expected))

    [<Test>]
    member _.``a retry is reported with the next try, the wait and the reason``() =
        let mutable calls = 0
        let handler =
            Handler(fun url body ->
                calls <- calls + 1
                if calls = 1 then HttpStatusCode.TooManyRequests, (JsonObject() :> JsonNode)
                else reply url body)
        let events = ResizeArray<RunEvent>()
        let deps = { deps handler [] (ResizeArray()) with OnEvent = events.Add }

        Humanizer.Translators.google deps CancellationToken.None "key" "ja" "fi" "hello" |> awaitUnit

        match List.ofSeq events with
        | [ Retrying(attempt, attempts, delay, reason) ] ->
            Assert.That(attempt, Is.EqualTo 2)
            Assert.That(attempts, Is.EqualTo 4)
            Assert.That(delay, Is.EqualTo(TimeSpan.FromSeconds 1.0))
            Assert.That(reason, Does.Contain "429")
        | other -> Assert.Fail $"expected one retry, got %A{other}"

    [<Test>]
    member _.``a timed out call is reported in plain words``() =
        let mutable calls = 0
        let handler =
            Handler(fun url body ->
                calls <- calls + 1
                if calls = 1 then raise (System.Threading.Tasks.TaskCanceledException())
                else reply url body)
        let events = ResizeArray<RunEvent>()
        let deps = { deps handler [] (ResizeArray()) with OnEvent = events.Add }

        Humanizer.Translators.google deps CancellationToken.None "key" "ja" "fi" "hello" |> awaitUnit

        match List.ofSeq events with
        | [ Retrying(_, _, _, reason) ] -> Assert.That(reason, Is.EqualTo "the request timed out")
        | other -> Assert.Fail $"expected one retry, got %A{other}"
