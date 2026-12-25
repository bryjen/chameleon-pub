module Ats.Tests.LlmTests

open System
open System.Net
open System.Net.Http
open System.Text
open System.Text.Json.Nodes
open System.Threading
open System.Threading.Tasks
open NUnit.Framework
open Ats.Types
open Ats.Prompts
open Ats.Llm
open Ats.Tests.Fixtures

let private promptCases () = cases "prompt"

[<TestCaseSource("promptCases")>]
let ``the prompt matches the TypeScript`` (case: JsonNode) =
    let input = case["input"]
    // the TypeScript cut the job post at 4,000 characters; the port reads more (`jobLimit`), so cut it here
    let job =
        input["job"]
        |> Option.ofObj
        |> Option.map (fun node -> node.GetValue<string>())
        |> Option.map (fun job -> job.Substring(0, min 4000 job.Length))
    assertJson case["expect"] (toJson (fullScoring (input["resume"].GetValue<string>()) job))

/// Records the last request and answers with a fixed status and body.
type private Handler(status: HttpStatusCode, body: string) =
    inherit HttpMessageHandler()
    member val Url = "" with get, set
    member val Authorization = "" with get, set
    member val Body = "" with get, set

    override this.SendAsync(request, ct) =
        task {
            this.Url <- string request.RequestUri
            this.Authorization <- string request.Headers.Authorization
            let! sent = request.Content.ReadAsStringAsync(ct)
            this.Body <- sent
            return new HttpResponseMessage(status, Content = new StringContent(body, Encoding.UTF8, "application/json"))
        }

/// Never answers, so only a timeout or a cancellation ends the request.
type private Silent() =
    inherit HttpMessageHandler()

    override _.SendAsync(_, ct) =
        task {
            do! Task.Delay(Timeout.Infinite, ct)
            return new HttpResponseMessage(HttpStatusCode.OK)
        }

let private answer (content: string) (finish: string) =
    let quoted = JsonValue.Create(content).ToJsonString()
    $"""{{"choices":[{{"message":{{"content":{quoted}}},"finish_reason":"{finish}"}}]}}"""

let private settings =
    { LlmSettings.defaults with BaseUrl = "https://x.test/openai/v1"; ApiKey = "k" }

let private send (handler: HttpMessageHandler) (settings: LlmSettings) : string =
    use http = new HttpClient(handler)
    (openAiCompatible http settings "hello" CancellationToken.None).GetAwaiter().GetResult()

[<Test>]
let ``posts one user message in JSON mode`` () =
    let handler = new Handler(HttpStatusCode.OK, answer "{\"a\":1}" "stop")
    equal "{\"a\":1}" (send handler settings)
    equal "https://x.test/openai/v1/chat/completions" handler.Url
    equal "Bearer k" handler.Authorization
    let expected =
        JsonNode.Parse
            """{"model":"DeepSeek-V3.2","messages":[{"role":"user","content":"hello"}],"temperature":0.3,"top_p":0.85,"max_tokens":8192,"response_format":{"type":"json_object"}}"""
    assertJson expected (JsonNode.Parse handler.Body)

[<Test>]
let ``a base URL that already names the endpoint is left alone`` () =
    let handler = new Handler(HttpStatusCode.OK, answer "x" "stop")
    send handler { settings with BaseUrl = "https://x.test/v1/chat/completions/" } |> ignore
    equal "https://x.test/v1/chat/completions" handler.Url

[<Test>]
let ``omits sampling for reasoning models`` () =
    let handler = new Handler(HttpStatusCode.OK, answer "x" "stop")
    send handler { settings with Model = "GPT-5.5" } |> ignore
    let sent = (JsonNode.Parse handler.Body).AsObject()
    equal [ "messages"; "model"; "response_format" ] ([ for pair in sent -> pair.Key ] |> List.sort)

[<Test>]
let ``a reply cut off by length is an EngineError`` () =
    let handler = new Handler(HttpStatusCode.OK, answer "half" "length")
    Assert.Throws<EngineError>(fun () -> send handler settings |> ignore) |> ignore

[<Test>]
let ``a missing content is an EngineError`` () =
    let handler = new Handler(HttpStatusCode.OK, """{"choices":[]}""")
    Assert.Throws<EngineError>(fun () -> send handler settings |> ignore) |> ignore

[<Test>]
let ``an HTTP error is thrown`` () =
    let handler = new Handler(HttpStatusCode.Unauthorized, "{}")
    Assert.Throws<HttpRequestException>(fun () -> send handler settings |> ignore) |> ignore

[<Test>]
let ``no endpoint or key is an EngineError before any request`` () =
    for broken in [ { settings with BaseUrl = "" }; { settings with ApiKey = "" } ] do
        let handler = new Handler(HttpStatusCode.OK, answer "x" "stop")
        Assert.Throws<EngineError>(fun () -> send handler broken |> ignore) |> ignore
        equal "" handler.Url

[<Test>]
let ``the request is given up after the timeout`` () =
    let slow = { settings with Timeout = TimeSpan.FromMilliseconds 50.0 }
    Assert.Catch<OperationCanceledException>(fun () -> send (new Silent()) slow |> ignore) |> ignore
