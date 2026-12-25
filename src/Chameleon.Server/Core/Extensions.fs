module Chameleon.Server.Core.Extensions

open System
open System.Security.Claims
open System.Threading.Tasks
open Microsoft.AspNetCore.Http
open Microsoft.Extensions.DependencyInjection
open Microsoft.Extensions.Logging

open FsToolkit.ErrorHandling

open Chameleon.Common.Types

type LogCategoryPresets =
    | Ai
    | Tailor
with
    override this.ToString() =
        match this with
        | Ai -> "Ai"
        | Tailor -> "Tailor"

/// <inheritdoc/>
type HttpContext with
    /// Returns basic authentication information <see cref="AuthInfo"/>, or None when no one is signed in.
    member this.TryExtractAuthInfo() : AuthInfo option =
        option {
            let ctx = this
            let! claims = if ctx.User.Identity <> null && ctx.User.Identity.IsAuthenticated then Some ctx.User else None
            let try_get_from_claim = fun (claim_type: string) -> claims.FindFirst(claim_type) |> Option.ofObj |> Option.map _.Value
            let! user_id = try_get_from_claim ClaimTypes.NameIdentifier
            let! email = try_get_from_claim ClaimTypes.Email
            let! name = try_get_from_claim ClaimTypes.Name

            let! auth_source_raw = try_get_from_claim "auth_source"
            let! auth_source =
                match auth_source_raw with
                | s when s = "google" -> Some AuthProvider.Google
                | s when s = "github" -> Some AuthProvider.Github
                | _ -> None
            // optional: present only when the provider gave them
            let avatar = try_get_from_claim "avatar_url"
            let profile = try_get_from_claim "profile_url"
            return
                { Id = user_id
                  Email = email
                  FirstName = name
                  Provider = auth_source
                  AvatarUrl = avatar
                  ProfileUrl = profile }
        }

    member this.GetLogger(category_name: string) : ILogger =
        let services = this.RequestServices
        let lf = services.GetRequiredService<ILoggerFactory>()
        lf.CreateLogger(category_name)
        
    member this.GetLogger(log_cat: LogCategoryPresets) : ILogger =
        let as_string = log_cat.ToString()
        this.GetLogger(as_string)
       
        
    // 'flash' system (by usage):
    // - persist a cookie of a shared key on the browser, store string information.
    // - cookie then gets passed throughout as the request propagates.
    // - allows information to survive the switching of handlers.
    //
    // ex. set error message -> redirect -> other page handler/view can poll for this, act on it on agreed conventions
        
    member private this.FlashKey = "chameleon-flash"
        
    member this.AttachFlashCookieMsg (msg: string) : unit =
        let cookie_options = CookieOptions(HttpOnly = true, MaxAge = TimeSpan.FromSeconds 30.)
        this.Response.Cookies.Append(this.FlashKey, msg, cookie_options)
        
    member this.TryGetFlashCookieMsg () : string option =
        match this.Request.Cookies.TryGetValue this.FlashKey with
        | true, msg ->
            this.Response.Cookies.Delete this.FlashKey
            Some msg
        | _ -> None
