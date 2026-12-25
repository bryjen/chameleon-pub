/// The cover letter editor. Recompiling is saving: the letter is stored once its PDF has compiled.
module Chameleon.Server.Handlers.Edit

open System
open System.Threading.Tasks

open Giraffe
open Giraffe.EndpointRouting
open FsToolkit.ErrorHandling
open Microsoft.AspNetCore.Http
open Microsoft.Extensions.Logging

open Chameleon.Common.Types
open Chameleon.Server.Ai
open Chameleon.Server.Config
open Chameleon.Server.Core.Repo
open Chameleon.Server.Handlers
open Chameleon.Server.Pdf
open Chameleon.Server.Views

type Endpoint = Routers.Endpoint

/// The letter as the editor holds it: the greeting, then one line per paragraph. The PDF adds the sign-off.
let private editor_text (letter: CoverLetter) : string =
    letter.Salutation :: letter.Paragraphs |> String.concat "\n"

let private parse_letter (current: CoverLetter) (text: string) : Result<CoverLetter, string> =
    let lines =
        text.Replace("\r\n", "\n").Split('\n')
        |> Array.map _.Trim()
        |> Array.filter (fun line -> line <> "")
        |> List.ofArray
    match lines with
    | salutation :: paragraphs -> Ok { current with Salutation = salutation; Paragraphs = paragraphs }
    | [] -> Result.Error "The letter is empty."

/// None unless the run is finished and has a cover letter.
let private try_cover (run: TailorRun) : (TailoredDocs * CoverDoc) option =
    match run.Config.Cover, run.Docs with
    | Write _, Some ({ Cover = Some cover } as docs) when Tailor.is_finished run -> Some (docs, cover)
    | _ -> None

let private find_cover (tailor_repo: TailorRepo) (owner: Guid) (ctx: HttpContext) (raw_id: string) =
    task {
        match try_parse_guid raw_id with
        | None -> return None
        | Some id ->
            let! run = tailor_repo.TryGetRun ctx.RequestAborted owner id
            return run |> Option.bind (fun run -> try_cover run |> Option.map (fun found -> run, found))
    }

// full view
let private edit_view_handler (tailor_repo: TailorRepo) (owner: Guid) (raw_id: string) : HttpHandler =
    fun (next: HttpFunc) (ctx: HttpContext) ->
        taskResult {
            let! found = find_cover tailor_repo owner ctx raw_id
            let! run, (_, cover) = found |> Result.requireSome "No such cover letter."
            return htmlView (Edit.page run.Id (editor_text cover.Letter))
        }
        |> TaskResult.defaultWith missing_str
        |> Task.bind (fun respond -> respond next ctx)

let private compile (latex: LatexConfig) (contact: Contact) (run_id: Guid) (letter: CoverLetter) : unit =
    let dir = Dir.create (Dir.run_dir latex.OutRoot run_id)
    Cover.generate_cover_letter latex.TexBin ignore dir contact letter |> ignore
    Dir.release dir

let private recompile_handler
        (latex: LatexConfig)
        (resume_repo: ResumeRepo)
        (tailor_repo: TailorRepo)
        (owner: Guid)
        (raw_id: string)
        : HttpHandler =
    fun (next: HttpFunc) (ctx: HttpContext) ->
        taskResult {
            let! found = find_cover tailor_repo owner ctx raw_id
            let! run, (docs, cover) = found |> Result.requireSome (missing_str "No such cover letter.")
            let! body = ctx.ReadBodyFromRequestAsync()
            let! letter =
                parse_letter cover.Letter body
                |> Result.mapError (fun message -> setStatusCode 400 >=> text message)
            let! contact = resume_repo.GetContact ctx.RequestAborted owner
            try
                do! Task.Run(fun () -> compile latex contact run.Id letter)
                let edited = { cover with Letter = letter; Text = Docs.cover_text contact letter }
                do! tailor_repo.SaveEdit ctx.RequestAborted run.Id { docs with Cover = Some edited }
                return setStatusCode 204
            with ex ->
                ctx.GetLogger("Edit").LogError(ex, "Cover letter did not compile for {RunId}", run.Id)
                return!
                    Result.Error (setStatusCode 422 >=> text "The PDF did not compile. Nothing was saved.")
        }
        |> TaskResult.defaultWith id
        |> Task.bind (fun respond -> respond next ctx)

let public get_endpoints (resolved: ResolvedServices) : Endpoint list = [
    GET [
        routef "/tailor/%s/edit/cover" (fun raw_id ->
            for_user resolved.UserRepo (fun _ owner -> edit_view_handler resolved.TailorRepo owner raw_id))
    ]
    POST [
        routef "/tailor/%s/edit/cover" (fun raw_id ->
            for_user_api resolved.UserRepo (fun _ owner ->
                recompile_handler resolved.Latex resolved.ResumeRepo resolved.TailorRepo owner raw_id))
    ]
]
