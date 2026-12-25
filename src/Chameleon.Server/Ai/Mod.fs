module Chameleon.Server.Ai.Mod

open System.Diagnostics
open System.Globalization
open System.Threading
open System.Threading.Tasks

open Microsoft.Extensions.Logging

open Chameleon.Common.Types
open Chameleon.Server.Ai.Steps
open Chameleon.Server.Config
open Chameleon.Server.Core.Repo
open Chameleon.Server.Pdf

/// Compiles the run's PDFs into `{OutRoot}/{run id}`. Throws on a failed compile; the job turns that into `Failed`.
let private render_pdfs
        (latex: LatexConfig)
        (callbacks: TailorCallbacks)
        (elapsed: unit -> int)
        (contact: Contact)
        (run: TailorRun)
        (docs: TailoredDocs)
        : unit =
    let log (level: LogLevel) (message: string) =
        callbacks.OnLog
            { ElapsedMs = elapsed ()
              Level = level
              Step = Render
              Message = message }
    // Every latexmk line goes to the run log. latexmk writes routine progress to stderr too,
    // so both streams are logged at Debug; a failed compile is reported once, at Error.
    let on_log (entry: Compile.PdfLog) =
        match entry with
        | Compile.Info message
        | Compile.Error message -> log Debug message
    let compile_logged (name: string) (build: unit -> 'a) : 'a =
        try
            build ()
        with ex ->
            log Error $"{name} failed: {ex.Message}"
            reraise ()
    let dir = Dir.create (Dir.run_dir latex.OutRoot run.Id)
    callbacks.OnStep Render Running (elapsed ())
    callbacks.OnSubstep Render 0
    log Info "Compiling CV"
    let cv_path = compile_logged "CV" (fun () -> Cv.generate_cv latex.TexBin on_log dir contact docs.Cv.Resume)
    log Debug $"Wrote {cv_path}"
    let letter = docs.Cover |> Option.map _.Letter
    if TailorConfig.writes_cover run.Config then
        callbacks.OnSubstep Render 1
        log Info "Compiling cover letter"
    match compile_logged "Cover letter" (fun () -> Cover.generate_cover_letter_for run.Config latex.TexBin on_log dir contact letter) with
    | Some cover_path -> log Debug $"Wrote {cover_path}"
    | None when TailorConfig.writes_cover run.Config -> log Warn "No cover letter in the docs; skipped"
    | None -> ()
    Dir.release dir
    callbacks.OnStep Render Done (elapsed ())

/// Runs one step: marks it running, hands it a context that logs under that step, marks it done.
let private run_step
        (callbacks: TailorCallbacks)
        (elapsed: unit -> int)
        (ct: CancellationToken)
        (model: Model)
        (step: TailorStep)
        (work: StepCtx -> 'a Task)
        : 'a Task =
    task {
        callbacks.OnStep step Running (elapsed ())
        let ctx =
            { Log =
                fun level message ->
                    callbacks.OnLog
                        { ElapsedMs = elapsed ()
                          Level = level
                          Step = step
                          Message = message }
              Substep = callbacks.OnSubstep step
              Model = model
              Ct = ct }
        let! result = work ctx
        callbacks.OnStep step Done (elapsed ())
        return result
    }

/// A scan's progress as the run log names it.
let private log_scan (ctx: StepCtx) (event: global.Ats.Types.RunEvent) =
    let count (n: int) = n.ToString("N0", CultureInfo.InvariantCulture)
    match event with
    | global.Ats.Types.Asking model -> ctx.Log Debug $"Asking {model}…"
    | global.Ats.Types.InputCut (what, kept, total) ->
        ctx.Log Warn $"{what} cut to {count kept} of {count total} characters"
    | global.Ats.Types.Replied elapsed_ms ->
        let took = (float elapsed_ms / 1000.0).ToString("F1", CultureInfo.InvariantCulture)
        ctx.Log Debug $"The model replied in {took}s"
    | global.Ats.Types.FellBack reason ->
        ctx.Log Warn $"The model failed ({reason.TrimEnd('.')}); using the backup rules"

let private log_scores (ctx: StepCtx) (report: AtsReport) =
    let who =
        if report.Sample then "Sample"
        elif report.ByRules then "Backup rule"
        else "Model"
    let scores =
        report.Systems
        |> List.map (fun result -> $"{AtsSystemId.name result.System} {result.Score}")
        |> String.concat ", "
    ctx.Log Info $"{who} scores: {scores}"
    if report.Systems.Length < 6 then
        ctx.Log Warn $"Only {report.Systems.Length} of 6 systems came back"

/// Scores the tailored resume and stores the report, which is all the review page reads. The scan is extra to the
/// documents, so its failure does not fail the run; a cancelled run still cancels.
let internal scan_resume
        (scan: Ats.AtsScanner)
        (ats_repo: AtsRepo)
        (source: Resume)
        (run: TailorRun)
        (docs: TailoredDocs)
        (ctx: StepCtx)
        : unit Task =
    task {
        ctx.Substep 0
        try
            let input: Ats.AtsInput =
                { Parcours = source
                  Job = run.JobDescription
                  Tailored = docs.Cv }
            match! scan input (log_scan ctx) ctx.Ct with
            | Some report ->
                do! ats_repo.Save ctx.Ct run.Id report
                log_scores ctx report
                ctx.Log Info "ATS scan saved"
            | None -> ctx.Log Warn "The ATS scan returned nothing"
        with error when not ctx.Ct.IsCancellationRequested ->
            ctx.Log Warn $"ATS scan failed: {error.Message}"
    }

/// Raw (tailor CV, write cover) -> Humanize -> Touchup -> Render -> ATS scan. Humanize and Touchup only touch the
/// cover letter, so a run without one goes straight from Raw to Render (`TailorStep.for_config`).
let generate_tailor
        (log: ILogger)
        (steps: TailorSteps)
        (scan: Ats.AtsScanner)
        (latex: LatexConfig)
        (tailor_repo: TailorRepo)
        (ats_repo: AtsRepo)
        (callbacks: TailorCallbacks)
        (ct: CancellationToken)
        (contact: Contact)
        (resume: Resume)
        (run: TailorRun)
        : TailoredDocs Task =
    task {
        log.LogInformation("Tailoring documents for {RunId}", run.Id)
        let clock = Stopwatch.StartNew()
        let elapsed () = int clock.ElapsedMilliseconds
        let step s work = run_step callbacks elapsed ct run.Config.Model s work
        let job = run.JobDescription

        let! cv, letter =
            step Raw (fun ctx ->
                task {
                    let! cv = steps.TailorCv ctx resume job
                    match run.Config.Cover with
                    | Write spec ->
                        let! letter = steps.WriteCover ctx spec cv job
                        return cv, Some letter
                    | Skip ->
                        ctx.Log Info "Cover letter turned off for this run; skipping"
                        return cv, None
                })

        let! letter =
            match letter with
            | None -> Task.FromResult None
            | Some letter ->
                task {
                    let! humanized = step Humanize (fun ctx -> steps.Humanize ctx run.Config.Humanizer run.Config.HumanizerChecks cv letter.Paragraphs)
                    let! paragraphs =
                        if run.Config.LlmTouchup then
                            step Touchup (fun ctx -> steps.Touchup ctx cv letter.Paragraphs humanized)
                        else
                            Task.FromResult humanized
                    let stages = { Draft = letter.Paragraphs; Humanized = humanized }
                    return Some ({ letter with Paragraphs = paragraphs }, stages)
                }

        let docs = Docs.build contact cv letter
        do! tailor_repo.SaveDocuments ct run.Id docs
        log.LogInformation("Tailored documents stored {RunId}", run.Id)
        render_pdfs latex callbacks elapsed contact run docs
        log.LogInformation("PDFs written for {RunId}", run.Id)
        do! step AtsScan (scan_resume scan ats_repo resume run docs)
        callbacks.OnLog
            { ElapsedMs = elapsed ()
              Level = Info
              Step = AtsScan
              Message = "Done. Total " + (float (elapsed ()) / 1000.0).ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + "s" }
        return docs
    }
