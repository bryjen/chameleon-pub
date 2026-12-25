[<AutoOpen>]
module Chameleon.Server.Handlers.Helpers

open System
open System.Threading.Tasks

open Giraffe
open Giraffe.ViewEngine

open Chameleon.Common.Types
open Chameleon.Server.Ai.Steps
open Chameleon.Server.Config
open Chameleon.Server.Core.Extensions
open Chameleon.Server.Core.Repo
open Microsoft.AspNetCore.Authentication.Cookies
open Microsoft.AspNetCore.Http
open Microsoft.Extensions.Logging

open FsToolkit.ErrorHandling

open Chameleon.Server


type ResolvedServices =
    { UserRepo: UserRepo
      ResumeRepo: ResumeRepo
      TailorRepo: TailorRepo
      AtsRepo: AtsRepo
      /// The steps one run uses, chosen from its own settings. Resolved once, at the top, in Program.fs.
      StepsFor: Chameleon.Common.Types.TailorConfig -> TailorSteps
      /// The reviewer for one run's letter, chosen the same way.
      ReviewFor: Chameleon.Common.Types.TailorConfig -> Chameleon.Server.Ai.Evaluate.Reviewer
      /// The ATS scan for one run.
      ScanFor: Chameleon.Common.Types.TailorConfig -> Chameleon.Server.Ai.Ats.AtsScanner
      /// The AI detector for one run's letter. None leaves the detector panel out.
      DetectFor: Chameleon.Common.Types.TailorConfig -> Chameleon.Server.Ai.Detector.Detector option
      Latex: LatexConfig }


let invoke_handler<'a> (next: HttpFunc) (ctx: HttpContext) (task: HttpHandler) : HttpContext Option Task =
    Task.bind (fun f -> f next ctx) (task |> Task.FromResult)
    
let invoke_handler_task<'a> (next: HttpFunc) (ctx: HttpContext) (task: HttpHandler Task) : HttpContext Option Task =
    Task.bind (fun f -> f next ctx) task

let try_parse_guid (guid_str: string) : Guid option =
    match Guid.TryParse guid_str with
    | true, guid -> Some guid
    | false, _ -> None

/// equivalent of <c>redirectTo</c> considering htmx context
let public navigate_to (ctx: HttpContext) (url: string) : HttpHandler =
    match ctx.Request.Headers.ContainsKey "HX-Request" with
    | true -> setHttpHeader "HX-Redirect" url
    | false -> redirectTo false url

// internal handler helpers
let public try_get_user (user_repo: UserRepo) (ctx: HttpContext) : TaskResult<User option, string> =
    match ctx.TryExtractAuthInfo() with
    | None -> TaskResult.ok None
    | Some auth_info -> user_repo.TryGetUser ctx.RequestAborted auth_info.Email

    
    
[<AutoOpen>]
module ErrorHandling =
    // TODO: evaluate, might be temp    
    exception AppException of string
    let or_raise (tr: Task<Result<'a, string>>) : Task<'a> =
        task {
            match! tr with
            | Ok v -> return v
            | Result.Error e -> return raise (AppException e)
        } 
        
        
        
[<AutoOpen>]
module Composition =
    /// <inheritdoc />
    let missing_str msg: HttpHandler =
        setStatusCode 404 >=> htmlView (Views.Error.not_found msg)
        
    /// <inheritdoc />
    let missing: HttpHandler = missing_str String.Empty

    /// <inheritdoc />
    let redirect_to_login: HttpHandler =
        fun (next: HttpFunc) (ctx: HttpContext) ->
            (navigate_to ctx "/login") next ctx

    /// <inheritdoc />
    let redirect_to_onboarding: HttpHandler =
        fun (next: HttpFunc) (ctx: HttpContext) ->
            (navigate_to ctx "/onboarding") next ctx

    /// <inheritdoc />
    let unauthorized : HttpHandler =
        setStatusCode 401 >=> text "Unauthorized."

    /// <inheritdoc />
    let user_404_default_handler : HttpHandler =
        // default response to auth state valid but user not found
        // -> clear auth state, force recreate, which should recreate a new user
        signOut CookieAuthenticationDefaults.AuthenticationScheme
        >=> redirect_to_login

    /// <inheritdoc />
    let require_authed_full
            (user_repo: UserRepo)
            (on_not_authed: HttpHandler)
            (on_user_not_found: HttpHandler)
            (next_on_find: AuthInfo * User -> HttpHandler)
            : HttpHandler =
        fun (next: HttpFunc) (ctx: HttpContext) ->
            match ctx.TryExtractAuthInfo() with
            | None ->
                on_not_authed
                |> invoke_handler next ctx
            | Some auth_info ->
                taskResult {
                    let! user_opt = user_repo.TryGetUser ctx.RequestAborted auth_info.Email |> or_raise
                    let! user = user_opt |> Result.requireSome "couldn't find user"
                    return next_on_find (auth_info, user)
                }
                |> TaskResult.defaultWith (fun _ -> on_user_not_found)
                |> invoke_handler_task next ctx

    /// <inheritdoc />
    let require_authed (user_repo: UserRepo) (next_on_find: AuthInfo * User -> HttpHandler) : HttpHandler =
        require_authed_full user_repo redirect_to_login user_404_default_handler next_on_find

    /// <inheritdoc />
    let require_authed_onboarded_full
            (user_repo: UserRepo)
            (on_not_authed: HttpHandler)
            (on_user_not_found: HttpHandler)
            (on_not_onboarded: HttpHandler)
            (next_on_onboarded: AuthInfo * User -> HttpHandler)
            : HttpHandler =
        require_authed_full user_repo on_not_authed on_user_not_found (fun (auth_info: AuthInfo, user: User) ->
            match user.Onboarded with
            | false -> on_not_onboarded
            | true -> next_on_onboarded (auth_info, user))

    /// <inheritdoc />
    let require_authed_onboarded
            (user_repo: UserRepo)
            (next_on_onboarded: AuthInfo * User -> HttpHandler)
            : HttpHandler =
        require_authed_onboarded_full user_repo redirect_to_login user_404_default_handler redirect_to_onboarding next_on_onboarded

    /// <inheritdoc />
    let require_authed_onboarded_api
            (user_repo: UserRepo)
            (next_on_onboarded: AuthInfo * User -> HttpHandler)
            : HttpHandler =
        require_authed_onboarded_full user_repo unauthorized user_404_default_handler unauthorized next_on_onboarded

/// A page for a signed-in, onboarded user. The handler gets the user's id, which scopes every run it reads.
let public for_user (user_repo: UserRepo) (handler: AuthInfo -> Guid -> HttpHandler) : HttpHandler =
    require_authed_onboarded user_repo (fun (auth, user) -> handler auth user.Id)

/// The same for SSE and form posts: 401 instead of a redirect.
let public for_user_api (user_repo: UserRepo) (handler: AuthInfo -> Guid -> HttpHandler) : HttpHandler =
    require_authed_onboarded_api user_repo (fun (auth, user) -> handler auth user.Id)
