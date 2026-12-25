/// The one-time onboarding steps. Signed-in users who have not finished are sent here by the guards in Helpers.fs.
///
///   GET  /onboarding           the details form (step 1)
///   POST /onboarding           validates and saves the details, then redirects to /onboarding/demo
///   GET  /onboarding/demo      the demo notice (step 2)
///   POST /onboarding/complete  sets the onboarded flag, then redirects to /
///
/// All POSTs check the antiforgery token.
module Chameleon.Server.Handlers.Onboarding

open System
open System.Threading.Tasks

open Giraffe
open Giraffe.EndpointRouting
open Microsoft.AspNetCore.Antiforgery
open Microsoft.AspNetCore.Http
open Microsoft.Extensions.DependencyInjection

open FsToolkit.ErrorHandling

open Chameleon.Common.Types
open Chameleon.Server
open Chameleon.Server.Core.Repo
open Chameleon.Server.Handlers

type Endpoint = Giraffe.EndpointRouting.Routers.Endpoint

/// The details after validation: trimmed, with blank optional fields as None.
type ProfileDetails =
    { FullName: string
      Portfolio: string option
      LinkedIn: string option }

let private max_name_length = 100

/// Checks the typed details. Name is required; the links are optional, and when given must be full https addresses.
let validate_onboarding (draft: OnboardingDraft) : Result<ProfileDetails, string list> =
    let name = draft.FullName.Trim()

    let name_error =
        if name = "" then Some "Enter your full name."
        elif name.Length > max_name_length then Some $"Full name must be {max_name_length} characters or fewer."
        else None

    let optional_https (label: string) (raw: string) : Result<string option, string> =
        let value = raw.Trim()

        if value = "" then Ok None
        else
            match Uri.TryCreate(value, UriKind.Absolute) with
            | true, uri when uri.Scheme = Uri.UriSchemeHttps -> Ok (Some value)
            | _ -> Result.Error $"{label} must be a full https:// address, or left blank."

    let portfolio = optional_https "Portfolio website" draft.Portfolio
    let linkedin = optional_https "LinkedIn profile" draft.LinkedIn

    let error_of (result: Result<string option, string>) : string list =
        match result with
        | Result.Error e -> [ e ]
        | Ok _ -> []

    let errors = (name_error |> Option.toList) @ error_of portfolio @ error_of linkedin

    if not errors.IsEmpty then Result.Error errors
    else
        let value (result: Result<string option, string>) : string option =
            match result with
            | Ok v -> v
            | Result.Error _ -> None

        Ok { FullName = name; Portfolio = value portfolio; LinkedIn = value linkedin }

/// True when the request carries a valid antiforgery token. Mismatches are reported as false, not thrown.
let private token_valid (ctx: HttpContext) : Task<bool> =
    task {
        let anti = ctx.RequestServices.GetRequiredService<IAntiforgery>()

        try
            do! anti.ValidateRequestAsync ctx
            return true
        with :? AntiforgeryValidationException ->
            return false
    }

let private token_for (ctx: HttpContext) : string =
    ctx.RequestServices.GetRequiredService<IAntiforgery>().GetAndStoreTokens(ctx).RequestToken

let private bad_token : HttpHandler =
    setStatusCode 400 >=> text "The form has expired. Reload the page and try again."

let private profile_handler (user_repo: UserRepo) : HttpHandler =
    require_authed user_repo (fun (auth, user) ->
        fun (next: HttpFunc) (ctx: HttpContext) ->
            task {
                if user.Onboarded then
                    return! redirectTo false "/" next ctx
                else
                    let draft: OnboardingDraft =
                        { FullName = user.FirstName
                          Portfolio = user.Portfolio |> Option.defaultValue ""
                          LinkedIn = user.LinkedIn |> Option.defaultValue "" }

                    return! htmlView (Views.Onboarding.profile auth (token_for ctx) draft []) next ctx
            })

let private save_profile_handler (user_repo: UserRepo) : HttpHandler =
    require_authed user_repo (fun (auth, user) ->
        fun (next: HttpFunc) (ctx: HttpContext) ->
            task {
                let! valid = token_valid ctx

                if not valid then
                    return! bad_token next ctx
                else
                    let! form = ctx.Request.ReadFormAsync()

                    let field (name: string) : string =
                        match form.TryGetValue name with
                        | true, v -> v.ToString()
                        | _ -> ""

                    let draft: OnboardingDraft =
                        { FullName = field "fullName"
                          Portfolio = field "portfolio"
                          LinkedIn = field "linkedin" }

                    match validate_onboarding draft with
                    | Result.Error errors ->
                        return! htmlView (Views.Onboarding.profile auth (token_for ctx) draft errors) next ctx
                    | Ok details ->
                        do! user_repo.SetDetails ctx.RequestAborted user.Id details.FullName details.Portfolio details.LinkedIn |> or_raise
                        return! redirectTo false "/onboarding/demo" next ctx
            })

let private demo_handler (user_repo: UserRepo) : HttpHandler =
    require_authed user_repo (fun (_, user) ->
        fun (next: HttpFunc) (ctx: HttpContext) ->
            task {
                if user.Onboarded then
                    return! redirectTo false "/" next ctx
                else
                    return! htmlView (Views.Onboarding.demo (token_for ctx)) next ctx
            })

let private complete_handler (user_repo: UserRepo) : HttpHandler =
    require_authed user_repo (fun (_, user) ->
        fun (next: HttpFunc) (ctx: HttpContext) ->
            task {
                let! valid = token_valid ctx

                if not valid then
                    return! bad_token next ctx
                else
                    do! user_repo.SetOnboarded ctx.RequestAborted user.Id |> or_raise
                    return! redirectTo false "/" next ctx
            })

let public get_endpoints (resolved: ResolvedServices) : Endpoint list = [
    GET [
        route "/onboarding" (profile_handler resolved.UserRepo)
        route "/onboarding/demo" (demo_handler resolved.UserRepo)
    ]
    POST [
        route "/onboarding" (save_profile_handler resolved.UserRepo)
        route "/onboarding/complete" (complete_handler resolved.UserRepo)
    ]
]
