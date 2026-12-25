/// Sign-in with Google or GitHub, and sign-out. The cookie is set by the OAuth callbacks in Program.fs.
module Chameleon.Server.Handlers.Auth

open System.Threading.Tasks

open AspNet.Security.OAuth.GitHub
open Giraffe
open Giraffe.EndpointRouting
open Microsoft.AspNetCore.Authentication
open Microsoft.AspNetCore.Authentication.Cookies
open Microsoft.AspNetCore.Authentication.Google
open Microsoft.AspNetCore.Http

open Chameleon.Common.Types
open Chameleon.Server
open Chameleon.Server.Handlers

type Endpoint = Giraffe.EndpointRouting.Routers.Endpoint

let private login_handler : HttpHandler = htmlView Views.Auth.login

let private auth_challenge_handler (provider: AuthProvider) : HttpHandler =
    let scheme =
        match provider with
        | Google -> GoogleDefaults.AuthenticationScheme
        | Github -> GitHubAuthenticationDefaults.AuthenticationScheme

    fun (_: HttpFunc) (ctx: HttpContext) ->
        task {
            let props = AuthenticationProperties(RedirectUri = "/")
            do! ctx.ChallengeAsync(scheme, props)
            return Some ctx
        }

let private logout_handler : HttpHandler =
    fun (next: HttpFunc) (ctx: HttpContext) ->
        task {
            do! ctx.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme)
            return! redirectTo false "/" next ctx
        }

let public get_endpoints (_: ResolvedServices) : Endpoint list = [
    GET [
        route "/login" login_handler
        route "/login/google" (auth_challenge_handler Google)
        route "/login/github" (auth_challenge_handler Github)
    ]
    POST [
        route "/logout" logout_handler
    ]
]
