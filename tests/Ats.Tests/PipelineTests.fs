module Ats.Tests.PipelineTests

open System
open System.Net.Http
open System.Text.Json.Nodes
open System.Threading
open System.Threading.Tasks
open NUnit.Framework
open Ats.Types
open Ats.LlmScore
open Ats.Pipeline
open Ats.Tests.Fixtures

let private normaliseCases () = cases "normalise"
let private extractCases () = cases "extract-json"

[<TestCaseSource("normaliseCases")>]
let ``reading a reply matches the TypeScript`` (case: JsonNode) =
    let results = [ for raw in case["input"].AsArray() -> normalise raw ]
    assertJson case["expect"] (toJson results)

[<TestCaseSource("extractCases")>]
let ``finding the JSON matches the TypeScript`` (case: JsonNode) =
    let found = extractJson (case["input"].GetValue<string>()) |> Option.toObj
    assertJson case["expect"] found

[<Test>]
let ``strings are coerced as JavaScript does`` () =
    let result = normalise (JsonNode.Parse """{"system":"Oracle Taleo","overallScore":"75.5","passesFilter":"false"}""")
    equal ("Taleo", 76, true) (result.System, result.OverallScore, result.PassesFilter)

let private input : ScoringInput =
    { ResumeText = "Jane Doe\njane@example.com\nExperience\n- Built 3 services in 2024"
      ResumeSkills = [ "C#" ]
      ResumeSections = [ "contact"; "experience" ]
      ExperienceBullets = [ "Built 3 services in 2024" ]
      EducationText = ""
      HasMultipleColumns = false
      HasTables = false
      HasImages = false
      PageCount = 1
      WordCount = 12
      JobDescription = Some "C# developer" }

let private good = """{"results":[{"system":"Workday","overallScore":88,"passesFilter":true}]}"""

type private Run =
    { Result: RunResult
      Prompts: string list
      Models: string list
      Events: RunEvent list }

let private runWith (ct: CancellationToken) (reply: unit -> Task<string>) (settings: LlmSettings) : Run =
    let prompts, models, events = ResizeArray(), ResizeArray(), ResizeArray()
    let chat : Chat =
        fun settings prompt _ ->
            prompts.Add prompt
            models.Add settings.Model
            reply ()
    let deps = { Chat = chat; OnEvent = events.Add }
    let result = (score deps settings ct input).GetAwaiter().GetResult()
    { Result = result
      Prompts = List.ofSeq prompts
      Models = List.ofSeq models
      Events = List.ofSeq events }

let private run (reply: string) =
    runWith CancellationToken.None (fun () -> Task.FromResult reply) LlmSettings.defaults

let private assertRules (run: Run) =
    match run.Result.Answered with
    | ByRules _ -> ()
    | ByModel -> Assert.Fail "the model should not have answered"
    equal 6 run.Result.Results.Length

[<Test>]
let ``a usable reply is the answer`` () =
    let run = run good
    equal ByModel run.Result.Answered
    equal [ "Workday", 88 ] [ for result in run.Result.Results -> result.System, result.OverallScore ]

[<Test>]
let ``the configured model reaches the chat call`` () =
    let settings = { LlmSettings.defaults with Model = "other-model" }
    let run = runWith CancellationToken.None (fun () -> Task.FromResult good) settings
    equal [ "other-model" ] run.Models

[<Test>]
let ``the prompt carries no email`` () =
    let prompt = (run good).Prompts.Head
    Assert.That(prompt.Contains "jane@example.com", Is.False)
    Assert.That(prompt.Contains "[email]", Is.True)

[<Test>]
let ``a throwing chat falls back to the rules`` () =
    let failing () : Task<string> = raise (HttpRequestException "boom")
    let run = runWith CancellationToken.None failing LlmSettings.defaults
    assertRules run
    equal (ByRules "boom") run.Result.Answered
    Assert.That(List.contains (FellBack "boom") run.Events, Is.True)

[<Test>]
let ``an empty results array falls back`` () =
    assertRules (run """{"results":[]}""")

[<Test>]
let ``an unreadable reply falls back`` () =
    for reply in [ "sorry"; "null"; """{"results":"none"}"""; """{"results":[null]}""" ] do
        assertRules (run reply)

[<Test>]
let ``a timeout falls back`` () =
    let slow () : Task<string> = Task.FromException<string>(TaskCanceledException())
    assertRules (runWith CancellationToken.None slow LlmSettings.defaults)

[<Test>]
let ``cancellation is not a fallback`` () =
    use source = new CancellationTokenSource()
    source.Cancel()
    for reply in [ (fun () -> Task.FromResult good)
                   (fun () -> Task.FromException<string>(HttpRequestException "boom")) ] do
        Assert.Catch<OperationCanceledException>(fun () -> runWith source.Token reply LlmSettings.defaults |> ignore)
        |> ignore

[<Test>]
let ``a resume with no text is not sent to the model`` () =
    let prompts = ResizeArray<string>()
    let chat : Chat =
        fun _ prompt _ ->
            prompts.Add prompt
            Task.FromResult good
    let deps = { Chat = chat; OnEvent = ignore }
    let result =
        (score deps LlmSettings.defaults CancellationToken.None { input with ResumeText = "  \n " }).GetAwaiter().GetResult()
    equal 0 prompts.Count
    equal 6 result.Results.Length

[<Test>]
let ``huge inputs still give a bounded prompt`` () =
    let seen = ResizeArray<string>()
    let chat : Chat =
        fun _ prompt _ ->
            seen.Add prompt
            Task.FromResult good
    let deps = { Chat = chat; OnEvent = ignore }
    let resume = String('a', 60_000)
    (scoreLlm deps LlmSettings.defaults CancellationToken.None resume (Some(String('j', 30_000)))).GetAwaiter().GetResult()
    |> ignore
    Assert.That(seen[0].Length, Is.LessThan 36_000)

[<Test>]
let ``a model answer is reported as asked and replied`` () =
    match (run good).Events with
    | [ Asking model; Replied elapsed ] ->
        equal "DeepSeek-V3.2" model
        Assert.That(elapsed, Is.GreaterThanOrEqualTo 0L)
    | other -> Assert.Fail $"unexpected events %A{other}"

[<Test>]
let ``a resume and a job post that get cut are reported before the call`` () =
    let events = ResizeArray<RunEvent>()
    let deps = { Chat = (fun _ _ _ -> Task.FromResult good); OnEvent = events.Add }
    let text = String.replicate 700 "built things "
    let job = String.replicate 1500 "csharp "
    (scoreLlm deps LlmSettings.defaults CancellationToken.None text (Some job)).GetAwaiter().GetResult() |> ignore
    match List.ofSeq events with
    | [ InputCut("Resume", 6000, resumeTotal); InputCut("Job post", 10000, 10500); Asking _; Replied _ ] ->
        Assert.That(resumeTotal, Is.GreaterThan 6000)
    | other -> Assert.Fail $"unexpected events %A{other}"

[<Test>]
let ``a timeout is reported in plain words`` () =
    let slow () : Task<string> = Task.FromException<string>(TaskCanceledException())
    let run = runWith CancellationToken.None slow LlmSettings.defaults
    equal (ByRules "the request timed out") run.Result.Answered
    equal [ Asking "DeepSeek-V3.2"; FellBack "the request timed out" ] run.Events
