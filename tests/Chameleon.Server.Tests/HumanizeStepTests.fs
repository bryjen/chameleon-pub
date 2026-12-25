module Chameleon.Server.Tests.HumanizeStepTests

open System
open System.Threading
open System.Threading.Tasks
open Microsoft.Extensions.Configuration
open NUnit.Framework
open Swensen.Unquote

open Chameleon.Common.Types
open Chameleon.Server
open Chameleon.Server.Config
open Chameleon.Server.Ai
open Chameleon.Server.Ai.Steps

let private paragraph = "I built the billing service and moved it to Azure last spring."

/// Runs the Humanize step on one paragraph; returns its result and what it logged.
let private humanized (rewrite: Live.HumanizerRunner) =
    // nothing on disk to point at: only what appsettings gives
    let config = HumanizerConfig.From(ConfigurationBuilder().Build())
    let ai = { ApiKey = "key"; ChatEndpoint = "https://example.invalid"; ModelName = "model" }
    let logs = ResizeArray()
    let ctx: StepCtx =
        { Log = fun level message -> logs.Add((level, message))
          Substep = ignore
          Model = TailorConfig.initial.Model
          Ct = CancellationToken.None }
    let resume: Resume = { Skills = []; Education = []; Experience = []; Projects = [] }
    let result = (Live.humanize_with rewrite ai config ctx Medium false resume [ paragraph ]).Result
    result, List.ofSeq logs

[<Test>]
let ``the humanizer runs with nothing but its settings`` () =
    let result, _ = humanized (fun _ _ _ _ _ _ text -> Task.FromResult("rewritten: " + text))
    test <@ result = [ "rewritten: " + paragraph ] @>

[<Test>]
let ``each humanizer step and retry reaches the job log under its paragraph`` () =
    let finished: Humanizer.Types.Step =
        { Index = 3; Engine = Humanizer.Types.Google; Direction = "JA → FI (翻译)"; Output = "abc"; Length = 412 }
    let _, logs =
        humanized (fun _ _ _ _ on_event _ text ->
            on_event (Humanizer.Types.StepStarted(Humanizer.Types.Chat "DeepSeek", "→ 中文 (中文改写)"))
            // error messages end with a full stop, which would sit inside the brackets
            on_event (Humanizer.Types.Retrying(2, 4, TimeSpan.FromSeconds 1.0, "the request timed out."))
            on_event (Humanizer.Types.StepFinished(finished, 1300L))
            Task.FromResult text)
    let reported =
        logs |> List.filter (fun (_, message) -> message.Contains "rewrite in" || message.Contains "try " || message.Contains "chars")
    test
        <@ reported =
            [ Debug, "[0] DeepSeek rewrite in Chinese…"
              Warn, "[0] a call failed (the request timed out); try 2 of 4 in 1s"
              Debug, "[0] Google JA → FI: 412 chars in 1.3s" ] @>
