module Chameleon.Server.Handlers.Tailor

open System
open System.Collections.Concurrent
open System.Diagnostics
open System.IO
open System.Net
open System.Threading
open System.Threading.Tasks

open Giraffe
open Giraffe.EndpointRouting

open Thoth.Json.System.Text.Json
open Microsoft.AspNetCore.Http
open FsToolkit.ErrorHandling

open Chameleon.Common
open Chameleon.Common.Types

open Chameleon.Server
open Chameleon.Server.Core
open Chameleon.Server.Core.Extensions
open Chameleon.Server.Core.Repo
open Chameleon.Server.Ai.Mod
open Chameleon.Server.Ai.Steps
open Chameleon.Server.Config
open Chameleon.Server.Handlers
open Chameleon.Server.Pdf

type Endpoint = Routers.Endpoint

let private jobs = ConcurrentDictionary<Guid, ObservableState<TailorEvent>>()

/// Only the steps this run will go through: no cover letter, no Humanize or Touchup.
let private initial_steps (config: TailorConfig) =
    TailorStep.for_config config |> List.map (fun step -> step, Pending)

let private apply_step (steps: (TailorStep * StepStatus) list) (step: TailorStep) (status: StepStatus) =
    steps
    |> List.map (fun (item, current) -> if item = step then item, status else item, current)

let private fold_events (config: TailorConfig) (events: TailorEvent list) : TailorEvent list =
    let steps, current, logs, times =
        events
        |> List.fold
            (fun (steps, current, logs, times) event ->
                match event with
                | StepChanged (step, status, elapsed_ms) ->
                    let current =
                        match status with
                        | Done -> None
                        | _ -> current
                    apply_step steps step status, current, logs, StepTime.apply times step status elapsed_ms
                | Substep (step, index) ->
                    steps, Some (step, index), logs, times
                | Log entry ->
                    steps, current, logs @ [ entry ], times
                | _ ->
                    steps, current, logs, times)
            (initial_steps config, None, [], [])
    let connected = TailorEvent.ClientConnected (steps, current, logs, times)
    match List.tryLast events with
    | Some (Completed _ as terminal)
    | Some (Failed _ as terminal) -> [ connected; terminal ]
    | _ -> [ connected ]

let private remember (tailor_repo: TailorRepo) (run_id: Guid) (job: ObservableState<TailorEvent>) (event: TailorEvent) =
    job.Update event
    tailor_repo.SaveEvents CancellationToken.None run_id (job.GetCumulativeState()) |> ignore

/// None for a run without a cover letter. Words are counted the way the documents page counts them.
let private run_stats (config: TailorConfig) (docs: TailoredDocs) : RunStats option =
    docs.Cover
    |> Option.map (fun cover ->
        let words =
            (Views.Documents.body_text cover.Text).Split([| ' '; '\n'; '\r'; '\t' |], StringSplitOptions.RemoveEmptyEntries)
        { Words = words.Length
          Rewrites = HumanizerStrength.rewrites config.Humanizer })

let private start_job
        (log: Microsoft.Extensions.Logging.ILogger)
        (steps_for: TailorConfig -> TailorSteps)
        (scan_for: TailorConfig -> Chameleon.Server.Ai.Ats.AtsScanner)
        (latex: LatexConfig)
        (resume_repo: ResumeRepo)
        (tailor_repo: TailorRepo)
        (ats_repo: AtsRepo)
        (owner: Guid)
        (run: TailorRun)
        =
    let job = ObservableState(TailorEvent.ClientConnected (initial_steps run.Config, None, [], []))
    if jobs.TryAdd(run.Id, job) then
        Task.Run(fun () ->
            task {
                try
                    let! contact = resume_repo.GetContact CancellationToken.None owner
                    let! resume = resume_repo.GetCurrent CancellationToken.None
                    let callbacks: TailorCallbacks =
                        { OnStep = fun step status elapsed_ms -> remember tailor_repo run.Id job (StepChanged (step, status, elapsed_ms))
                          OnSubstep = fun step index -> remember tailor_repo run.Id job (Substep (step, index))
                          OnLog = fun entry -> remember tailor_repo run.Id job (Log entry) }
                    let steps = steps_for run.Config
                    let scan = scan_for run.Config
                    let! docs =
                        generate_tailor log steps scan latex tailor_repo ats_repo callbacks CancellationToken.None contact resume run
                    remember tailor_repo run.Id job (Completed (run.Id, run_stats run.Config docs))
                with ex ->
                    remember tailor_repo run.Id job (Failed ex.Message)
            } :> Task)
        |> ignore

let private replay_job (config: TailorConfig) (events: TailorEvent list) : ObservableState<TailorEvent> =
    let job = ObservableState(TailorEvent.ClientConnected (initial_steps config, None, [], []))
    events |> List.iter job.Update
    job

let private events_handler (tailor_repo: TailorRepo) (owner: Guid) (job_id: Guid) : HttpHandler =
    fun (next: HttpFunc) (ctx: HttpContext) ->
        taskResult {
            let! stored = tailor_repo.TryGetRun ctx.RequestAborted owner job_id
            do! stored.IsSome |> Result.requireTrue "No such tailor run."
            let config =
                stored
                |> Option.map _.Config
                |> Option.defaultValue TailorConfig.initial

            let! job =
                match jobs.TryGetValue job_id with
                | true, live -> Some live
                | false, _ ->
                    match stored with
                    | Some run when not (List.isEmpty run.Events) -> Some (replay_job run.Config run.Events)
                    | _ -> None
                |> Result.requireSome "No such tailor run."
                
            let serialize event = Encode.toString 0 (Codecs.tailorEventEncoder event)
            do! SSE.start<TailorEvent> ctx serialize job (fold_events config) (fun e ->
                match e with
                | Completed _ | Failed _ -> SSE.Signal.Stop
                | _ -> SSE.Signal.Continue)
            
            // The stream has already been written, so the handler has nothing left to send.
            return fun (_: HttpFunc) (done_ctx: HttpContext) -> Task.FromResult (Some done_ctx)
        }
        |> TaskResult.defaultWith missing_str
        |> Task.bind (fun respond -> respond next ctx)

let public clip (text: string) =
    let line =
        text.Replace("\r\n", "\n").Split('\n')
        |> Array.tryFind (fun line -> line.Trim() <> "")
        |> Option.defaultValue "Untitled"
        |> _.Trim()
    if line.Length <= 42 then line else line.Substring(0, 41) + "…"

/// Finished means the PDFs are compiled too: documents are stored before rendering starts.
let public is_finished (run: TailorRun) =
    match List.tryLast run.Events with
    | Some (Completed _) -> true
    | Some _ -> false
    | None -> run.Docs.IsSome && not (jobs.ContainsKey run.Id)

let public run_links (runs: TailorRun list) (active: Guid option) : Views.Layout.RunLink list =
    runs
    |> List.map (fun run ->
        let status =
            match List.tryLast run.Events with
            | Some (Completed _) -> "Ready"
            | Some (Failed _) -> "Failed"
            | Some _ -> "Generating"
            | None when run.Docs.IsSome -> "Ready"
            | None -> "New"
        // A finished run opens its documents; anything still running or failed opens the live page.
        let href =
            if run.Docs.IsSome && is_finished run then $"/tailor/{run.Id}/documents"
            else $"/tailor/{run.Id}"
        { Id = run.Id
          Label = run.Id.ToString("N").Substring(0, 8)
          Detail = clip run.JobDescription
          Status = status
          Href = href
          Active = Some run.Id = active })

let private live_handler (resume_repo: ResumeRepo) (tailor_repo: TailorRepo) (auth: AuthInfo) (owner: Guid) (raw_id: string) : HttpHandler =
    fun (next: HttpFunc) (ctx: HttpContext) ->
        taskResult {
            let! id = try_parse_guid raw_id |> Result.requireSome "No such tailor run."
            let! contact = resume_repo.GetContact ctx.RequestAborted owner
            let! run = tailor_repo.TryGetRun ctx.RequestAborted owner id
            let! respond =
                match run with
                | Some run when jobs.ContainsKey id || not (List.isEmpty run.Events) ->
                    Ok (htmlView (Views.Tailor.live (Some auth) contact.Name run (is_finished run)))
                | Some run when run.Docs.IsSome -> Ok (navigate_to ctx $"/tailor/{id}/documents")
                | _ -> Result.Error "No such tailor run."
            return respond
        }
        |> TaskResult.defaultWith missing_str
        |> Task.bind (fun respond -> respond next ctx)

/// The `?cv=` and `?cover=` view names; anything not listed falls back.
let private query_view (ctx: HttpContext) (allowed: string list) (fallback: string) (name: string) : string =
    match ctx.TryGetQueryStringValue name with
    | Some value when List.contains value allowed -> value
    | _ -> fallback

let private documents_handler (resume_repo: ResumeRepo) (tailor_repo: TailorRepo) (auth: AuthInfo) (owner: Guid) (raw_id: string) : HttpHandler =
    fun (next: HttpFunc) (ctx: HttpContext) ->
        taskResult {
            let! id = try_parse_guid raw_id |> Result.requireSome "No such tailor run."
            let! contact = resume_repo.GetContact ctx.RequestAborted owner
            let! run = tailor_repo.TryGetRun ctx.RequestAborted owner id
            match run with
            | Some run when run.Docs.IsSome && is_finished run ->
                let cv_view = query_view ctx [ "text"; "preview" ] "preview" "cv"
                let cover_view = query_view ctx [ "draft"; "humanized"; "touchup"; "preview" ] "preview" "cover"
                let! edited_at = tailor_repo.TryGetEditedAt ctx.RequestAborted id
                return
                    htmlView (
                        Views.Documents.show (Some auth) contact.Name run run.Docs.Value (clip run.JobDescription) cv_view cover_view edited_at
                    )
            | Some run when jobs.ContainsKey id || not (List.isEmpty run.Events) ->
                return navigate_to ctx $"/tailor/{id}"
            | _ ->
                return! Result.Error "No such tailor run."
        }
        |> TaskResult.defaultWith missing_str
        |> Task.bind (fun respond -> respond next ctx)

/// Which file `/tailor/{id}/pdf/{kind}` serves. A known run's config decides the cover; a run the
/// repo has forgotten (app restarted) still gets whatever is on disk, so old PDFs stay inspectable.
let private try_pdf_path (dir: Dir.LatexGenDir) (run: TailorRun option) (kind: string) : string option =
    let on_disk (path: string) = if File.Exists path then Some path else None
    match kind, run with
    | "cv", _ -> on_disk dir.CvPath
    | "cover", Some run ->
        match Dir.resolve_cover run.Config dir with
        | Dir.Ready path -> Some path
        | Dir.Missing
        | Dir.NotRequested -> None
    | "cover", None -> on_disk dir.CoverPath
    | _ -> None

let private pdf_handler (latex: LatexConfig) (tailor_repo: TailorRepo) (owner: Guid) (raw_id: string, kind: string) : HttpHandler =
    fun (next: HttpFunc) (ctx: HttpContext) ->
        taskResult {
            let! id = try_parse_guid raw_id |> Result.requireSome "No such tailor run."
            // The run must be the owner's before any file is read: the cover fallback below needs no run record.
            let! run = tailor_repo.TryGetRun ctx.RequestAborted owner id
            do! run.IsSome |> Result.requireTrue "No such tailor run."
            let dir = Dir.at (Dir.run_dir latex.OutRoot id)
            let! path = try_pdf_path dir run kind |> Result.requireSome "No such PDF."
            let! bytes = File.ReadAllBytesAsync(path, ctx.RequestAborted)
            return
                setHttpHeader "Content-Type" "application/pdf"
                >=> setHttpHeader "Content-Disposition" $"inline; filename=\"{Path.GetFileName path}\""
                >=> setBody bytes
        }
        |> TaskResult.defaultWith missing_str
        |> Task.bind (fun respond -> respond next ctx)

#if DEBUG
/// Opens the run's PDF folder in the machine's file manager, with the CV selected when it is there. This starts a
/// program on the machine the server runs on, so it only answers requests from that machine.
let private open_folder_handler (latex: LatexConfig) (tailor_repo: TailorRepo) (owner: Guid) (raw_id: string) : HttpHandler =
    fun (next: HttpFunc) (ctx: HttpContext) ->
        taskResult {
            let remote = ctx.Connection.RemoteIpAddress
            do!
                (isNull remote || IPAddress.IsLoopback remote)
                |> Result.requireTrue (setStatusCode 403 >=> text "Only available on the machine running the app.")
            let! id = try_parse_guid raw_id |> Result.requireSome (missing_str "No such tailor run.")
            let! run = tailor_repo.TryGetRun ctx.RequestAborted owner id
            do! run.IsSome |> Result.requireTrue (missing_str "No such tailor run.")
            let dir = Dir.at (Dir.run_dir latex.OutRoot id)
            let folder = Path.GetDirectoryName dir.CvPath
            do! Directory.Exists folder |> Result.requireTrue (missing_str "This run has no folder yet.")
            let psi =
                if OperatingSystem.IsWindows() then
                    // explorer exits with 1 even when it worked, so the exit code is not looked at.
                    if File.Exists dir.CvPath then ProcessStartInfo("explorer.exe", $"/select,\"{dir.CvPath}\"")
                    else ProcessStartInfo("explorer.exe", $"\"{folder}\"")
                elif OperatingSystem.IsMacOS() then ProcessStartInfo("open", $"\"{folder}\"")
                else ProcessStartInfo("xdg-open", $"\"{folder}\"")
            psi.UseShellExecute <- false
            Process.Start psi |> ignore
            return setStatusCode 204
        }
        |> TaskResult.defaultWith id
        |> Task.bind (fun respond -> respond next ctx)
#endif

/// Reads the settings panel. An unchecked switch is not posted, so a missing field means "off".
let private parse_config (form: IFormCollection) : TailorConfig =
    let field (name: string) =
        match form.TryGetValue name with
        | true, value -> Some (value.ToString().Trim())
        | false, _ -> None
    let initial = TailorConfig.initial
    let cover =
        match field "generate-cover" with
        | Some "yes" ->
            // Only the lengths the panel offers; anything else falls back to the default.
            let spec =
                field "cover-length"
                |> Option.bind (fun text ->
                    match System.Int32.TryParse text with
                    | true, words when List.contains words CoverSpec.options -> Some (CoverSpec.of_words words)
                    | _ -> None)
            Write (Option.defaultValue CoverSpec.initial spec)
        | _ -> Skip
    let humanizer =
        match field "humanizer-strength" with
        | Some "light" -> Light
        | Some "strong" -> Strong
        | _ -> Medium
    let model =
        field "model"
        |> Option.bind Model.try_parse   // only models we list
        |> Option.defaultValue initial.Model
    // The demo has no live AI: every run uses the canned steps, whatever the form posts.
    let mode = Fake
    // Like the other switches, an unchecked one is simply not posted.
    let checks = field "humanizer-checks" = Some "yes"
    let touchup = field "llm-touchup" = Some "yes"
    { Cover = cover
      Humanizer = humanizer
      Model = model
      Mode = mode
      HumanizerChecks = checks
      LlmTouchup = touchup }

let private start_handler
        (resume_repo: ResumeRepo)
        (tailor_repo: TailorRepo)
        (ats_repo: AtsRepo)
        (steps_for: TailorConfig -> TailorSteps)
        (scan_for: TailorConfig -> Chameleon.Server.Ai.Ats.AtsScanner)
        (latex: LatexConfig)
        (owner: Guid)
        : HttpHandler =
    fun (next: HttpFunc) (ctx: HttpContext) ->
        taskResult {
            let! form = ctx.Request.ReadFormAsync()
            let job =
                match form.TryGetValue "job" with
                | true, value -> value.ToString().Trim()
                | false, _ -> ""
            do! job <> "" |> Result.requireTrue (setStatusCode 400 >=> text "Paste a job description.")
            let run =
                { Id = Guid.NewGuid()
                  JobDescription = job
                  Config = parse_config form
                  Docs = None
                  Events = [] }
            do! tailor_repo.AddRun ctx.RequestAborted owner run
            let log = ctx.GetLogger(LogCategoryPresets.Tailor)
            start_job log steps_for scan_for latex resume_repo tailor_repo ats_repo owner run
            return navigate_to ctx $"/tailor/{run.Id}"
        }
        |> TaskResult.defaultWith id
        |> Task.bind (fun respond -> respond next ctx)

let private guid_route (raw_id: string) (handler: Guid -> HttpHandler) : HttpHandler =
    match Guid.TryParse raw_id with
    | true, guid -> handler guid
    | false, _ -> setStatusCode 404 >=> text "no such job"

let public get_endpoints (resolved: ResolvedServices) : Endpoint list = [
    GET [
        routef "/tailor/%s/events" (fun id ->
            guid_route id (fun guid -> for_user_api resolved.UserRepo (fun _ owner -> events_handler resolved.TailorRepo owner guid)))
        routef "/tailor/%s/pdf/%s" (fun (raw_id, kind) ->
            for_user resolved.UserRepo (fun _ owner -> pdf_handler resolved.Latex resolved.TailorRepo owner (raw_id, kind)))
        routef "/tailor/%s/documents" (fun raw_id ->
            for_user resolved.UserRepo (fun auth owner -> documents_handler resolved.ResumeRepo resolved.TailorRepo auth owner raw_id))
        routef "/tailor/%s" (fun raw_id ->
            for_user resolved.UserRepo (fun auth owner -> live_handler resolved.ResumeRepo resolved.TailorRepo auth owner raw_id))
    ]
    POST [
        route "/tailor" (
            for_user_api resolved.UserRepo (fun _ owner ->
                start_handler
                    resolved.ResumeRepo
                    resolved.TailorRepo
                    resolved.AtsRepo
                    resolved.StepsFor
                    resolved.ScanFor
                    resolved.Latex
                    owner)
        )
#if DEBUG
        routef "/tailor/%s/open-folder" (fun raw_id ->
            for_user_api resolved.UserRepo (fun _ owner -> open_folder_handler resolved.Latex resolved.TailorRepo owner raw_id))
#endif
    ]
]
