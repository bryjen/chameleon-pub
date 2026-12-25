module Chameleon.Server.Tests.AtsStepTests

open System
open System.Text.RegularExpressions
open System.Threading
open System.Threading.Tasks
open Giraffe.ViewEngine
open Microsoft.AspNetCore.Http
open NUnit.Framework
open Swensen.Unquote

open Chameleon.Common.Types
open Chameleon.Server
open Chameleon.Server.Ai
open Chameleon.Server.Ai.Steps
open Chameleon.Server.Core.Repo

let private source: Resume =
    { Skills = [ { Label = "Languages"; Items = [ "C#" ] } ]; Education = []; Experience = []; Projects = [] }

let private tailored: Resume = { source with Skills = [] }

let private docs: TailoredDocs =
    { Cv = { Text = ""; Resume = tailored }
      Cover = None }

let private new_run () : TailorRun =
    { Id = Guid.NewGuid()
      JobDescription = "C# developer"
      Config = TailorConfig.initial
      Docs = Some docs
      Events = [] }

let private sample_report () : AtsReport =
    let input: Ats.AtsInput =
        { Parcours = source; Job = ""; Tailored = docs.Cv }
    (Ats.canned input ignore CancellationToken.None).Result.Value

let private stored (repo: AtsRepo) (id: Guid) =
    (repo.TryGet CancellationToken.None id).Result

[<Test>]
let ``the in-memory repo gives back what was saved, per run`` () =
    let repo = AtsRepo.InMemory()
    let first, second = Guid.NewGuid(), Guid.NewGuid()
    let report = sample_report ()
    (repo.Save CancellationToken.None first report).Wait()
    test <@ stored repo first = Some report @>
    test <@ stored repo second = None @>

[<Test>]
let ``every run ends with the ATS check`` () =
    for cover in [ Skip; Write CoverSpec.initial ] do
        let steps = TailorStep.for_config { TailorConfig.initial with Cover = cover }
        test <@ List.last steps = AtsScan @>

type private Scanned =
    { Repo: AtsRepo
      Run: TailorRun
      Logs: (LogLevel * string) list }

let private scan_with (ct: CancellationToken) (scanner: Ats.AtsScanner) : Scanned =
    let repo = AtsRepo.InMemory()
    let run = new_run ()
    let logs = ResizeArray()
    let ctx: StepCtx =
        { Log = fun level message -> logs.Add((level, message))
          Substep = ignore
          Model = run.Config.Model
          Ct = ct }
    (Mod.scan_resume scanner repo source run docs ctx).GetAwaiter().GetResult()
    { Repo = repo; Run = run; Logs = List.ofSeq logs }

[<Test>]
let ``the step scans the tailored resume against the source and saves the report`` () =
    let report = sample_report ()
    let inputs = ResizeArray<Ats.AtsInput>()
    let scanned =
        scan_with CancellationToken.None (fun input _ _ ->
            inputs.Add input
            Task.FromResult(Some report))
    test <@ List.ofSeq inputs = [ { Parcours = source; Job = "C# developer"; Tailored = docs.Cv } ] @>
    test <@ stored scanned.Repo scanned.Run.Id = Some report @>

[<Test>]
let ``a failed scan is logged and does not fail the run`` () =
    let scanned =
        scan_with CancellationToken.None (fun _ _ _ -> Task.FromException<AtsReport option>(exn "boom"))
    test <@ stored scanned.Repo scanned.Run.Id = None @>
    test <@ scanned.Logs |> List.exists (fun (level, message) -> level = Warn && message.Contains "boom") @>

[<Test>]
let ``a scan that returns nothing saves nothing`` () =
    let scanned = scan_with CancellationToken.None (fun _ _ _ -> Task.FromResult None)
    test <@ stored scanned.Repo scanned.Run.Id = None @>
    test <@ scanned.Logs |> List.exists (fun (level, _) -> level = Warn) @>

[<Test>]
let ``a cancelled run is not swallowed by the step`` () =
    use cancel = new CancellationTokenSource()
    cancel.Cancel()
    Assert.Catch<OperationCanceledException>(fun () ->
        scan_with cancel.Token (fun _ _ ct -> Task.FromCanceled<AtsReport option> ct) |> ignore)
    |> ignore

let private fragment (repo: AtsRepo) (run: TailorRun) : string =
    (Handlers.Review.ats_fragment repo (DefaultHttpContext()) run).Result
    |> RenderView.AsString.htmlNode

[<Test>]
let ``the review page shows the stored report`` () =
    let repo = AtsRepo.InMemory()
    let run = new_run ()
    let report = sample_report ()
    (repo.Save CancellationToken.None run.Id report).Wait()
    // every island gets a random element id
    let without_id (html: string) = Regex.Replace(html, "id=\"m-[0-9a-f]+\"", "")
    let expected = RenderView.AsString.htmlNode (Views.Review.ats_panel report)
    test <@ without_id (fragment repo run) = without_id expected @>

[<Test>]
let ``the review page says when no scan was saved`` () =
    let html = fragment (AtsRepo.InMemory()) (new_run ())
    test <@ html.Contains "There is no ATS scan for this run." @>

/// Scans with a scanner that reports `events` and returns `report`; gives what was logged.
let private logged (events: global.Ats.Types.RunEvent list) (report: AtsReport) =
    (scan_with CancellationToken.None (fun _ on_event _ ->
        List.iter on_event events
        Task.FromResult(Some report))).Logs

let private sample_scores = "Workday 72, Taleo 54, iCIMS 78, Greenhouse 84, Lever 80, SuccessFactors 76"

[<Test>]
let ``what the scan reports reaches the job log, then its scores`` () =
    let logs =
        logged
            [ global.Ats.Types.Asking "DeepSeek-V3.2"
              global.Ats.Types.InputCut("Job post", 4000, 7331)
              global.Ats.Types.Replied 15500L
              global.Ats.Types.FellBack "the request timed out." ]
            (sample_report ())
    test
        <@ logs =
            [ Debug, "Asking DeepSeek-V3.2…"
              Warn, "Job post cut to 4,000 of 7,331 characters"
              Debug, "The model replied in 15.5s"
              Warn, "The model failed (the request timed out); using the backup rules"
              Info, "Sample scores: " + sample_scores
              Info, "ATS scan saved" ] @>

[<Test>]
let ``the score line says who scored`` () =
    let report = { sample_report () with Sample = false }
    let line (logs: (LogLevel * string) list) = logs |> List.head |> snd
    test <@ line (logged [] report) = "Model scores: " + sample_scores @>
    test <@ line (logged [] { report with ByRules = true }) = "Backup rule scores: " + sample_scores @>

[<Test>]
let ``a reply with systems missing is warned about`` () =
    let report = sample_report ()
    let logs = logged [] { report with Sample = false; Systems = List.truncate 1 report.Systems }
    test <@ logs |> List.contains (Warn, "Only 1 of 6 systems came back") @>
