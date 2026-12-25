/// The review page of one tailor run. The page comes first; its three panels are fetched after it.
/// The letter review uses the run's model when the run uses live AI, and sample data otherwise.
module Chameleon.Server.Handlers.Review

open System.Threading.Tasks

open Giraffe
open Giraffe.EndpointRouting
open Giraffe.ViewEngine.HtmlElements
open Microsoft.AspNetCore.Http
open Microsoft.Extensions.Logging

open System
open Chameleon.Common.Types
open Chameleon.Server.Ai
open Chameleon.Server.Core.Repo
open Chameleon.Server.Handlers
open Chameleon.Server.Views

type Endpoint = Routers.Endpoint

/// None unless the id names a finished run.
let private find_run (tailor_repo: TailorRepo) (owner: Guid) (ctx: HttpContext) (raw_id: string) : Task<TailorRun option> =
    task {
        match try_parse_guid raw_id with
        | None -> return None
        | Some id ->
            let! run = tailor_repo.TryGetRun ctx.RequestAborted owner id
            return run |> Option.filter (fun run -> run.Docs.IsSome && Tailor.is_finished run)
    }

/// A fragment about one run. Failures come back as a notice with status 200, because htmx does not swap in
/// error responses.
let private fragment_handler
        (tailor_repo: TailorRepo)
        (owner: Guid)
        (name: string)
        (build: HttpContext -> TailorRun -> Task<XmlNode>)
        (raw_id: string)
        : HttpHandler =
    fun (next: HttpFunc) (ctx: HttpContext) ->
        task {
            match! find_run tailor_repo owner ctx raw_id with
            | None -> return! missing_str "No such tailor run." next ctx
            | Some run ->
                let! fragment =
                    task {
                        try
                            return! build ctx run
                        with ex when not ctx.RequestAborted.IsCancellationRequested ->
                            ctx.GetLogger("Review").LogError(ex, "{Step} failed for {RunId}", name, run.Id)
                            return Review.notice $"{name} did not run. The server log has the error."
                    }
                return! htmlView fragment next ctx
        }

// full view
let private review_view_handler
        (detect_for: TailorConfig -> Detector.Detector option)
        (resume_repo: ResumeRepo)
        (tailor_repo: TailorRepo)
        (auth: AuthInfo)
        (owner: Guid)
        (raw_id: string)
        : HttpHandler =
    fun (next: HttpFunc) (ctx: HttpContext) ->
        task {
            match! find_run tailor_repo owner ctx raw_id with
            | None -> return! missing_str "No such tailor run." next ctx
            | Some run ->
                let! contact = resume_repo.GetContact ctx.RequestAborted owner
                let show_detector = (Review.letter_of run).IsSome && (detect_for run.Config).IsSome
                return!
                    htmlView (Review.page (Some auth) contact.Name run (Tailor.clip run.JobDescription) show_detector) next ctx
        }

// partial view
let private review_fragment
        (review_for: TailorConfig -> Evaluate.Reviewer)
        (resume_repo: ResumeRepo)
        (ctx: HttpContext)
        (run: TailorRun)
        : Task<XmlNode> =
    task {
        match Review.letter_of run with
        | None -> return Review.notice "This run has no cover letter to review."
        | Some letter ->
            let! resume = resume_repo.GetCurrent ctx.RequestAborted
            let reviewer = review_for run.Config
            // The one call to the reviewer, a model call when the run uses live AI and so one on every page view:
            // a lookup of a stored result goes in front of it.
            match! reviewer run.Config.Model run.JobDescription letter resume ctx.RequestAborted with
            | Some report -> return Review.report report
            | None -> return Review.notice "The model's reply was not a usable review. Reload the page to try again."
    }

// partial view
let internal ats_fragment
        (ats_repo: AtsRepo)
        (ctx: HttpContext)
        (run: TailorRun)
        : Task<XmlNode> =
    task {
        // the pipeline scans and saves; this only reads
        match! ats_repo.TryGet ctx.RequestAborted run.Id with
        | Some report -> return Review.ats_panel report
        | None -> return Review.notice "There is no ATS scan for this run."
    }

// partial view
let private detector_fragment
        (detect_for: TailorConfig -> Detector.Detector option)
        (ctx: HttpContext)
        (run: TailorRun)
        : Task<XmlNode> =
    task {
        match detect_for run.Config, Review.letter_of run with
        | _, None -> return Review.notice "This run has no cover letter to check."
        | None, _ -> return Review.notice "The AI detector is not available for this run."
        | Some detect, Some letter ->
            // The one call to the detector: a lookup of a stored result goes in front of it.
            match! detect letter.Paragraphs ctx.RequestAborted with
            | Some report -> return Review.detector_panel report
            | None -> return Review.notice "The letter has no text to check."
    }

let public get_endpoints (resolved: ResolvedServices) : Endpoint list =
    [
        GET [
            routef "/tailor/%s/review" (fun raw_id ->
                for_user resolved.UserRepo (fun auth owner ->
                    review_view_handler resolved.DetectFor resolved.ResumeRepo resolved.TailorRepo auth owner raw_id))
            routef "/tailor/%s/review/ats" (fun raw_id ->
                for_user resolved.UserRepo (fun _ owner ->
                    fragment_handler resolved.TailorRepo owner "The ATS scan" (ats_fragment resolved.AtsRepo) raw_id))
            routef "/tailor/%s/review/detector" (fun raw_id ->
                for_user resolved.UserRepo (fun _ owner ->
                    fragment_handler resolved.TailorRepo owner "The AI detector" (detector_fragment resolved.DetectFor) raw_id))
            routef "/tailor/%s/review/letter" (fun raw_id ->
                for_user resolved.UserRepo (fun _ owner ->
                    fragment_handler resolved.TailorRepo owner "The review" (review_fragment resolved.ReviewFor resolved.ResumeRepo) raw_id))
        ]
    ]
