// potentially useful conventions to facilitate your reading:
// 1. `public` functions are for "full" views, which includes full html pages.
//    `internal` functions are for partial views, usually containing fragments which are substituted via htmx.

namespace Chameleon.Server.Handlers

open System
open System.Threading.Tasks

open Giraffe
open Giraffe.EndpointRouting

open Giraffe.OpenApi
open Microsoft.AspNetCore.Builder
open Microsoft.AspNetCore.Hosting
open Microsoft.AspNetCore.Http
open Microsoft.Extensions.Hosting
open Microsoft.Extensions.Logging

open Chameleon.Common.Types
open Chameleon.Server
open Chameleon.Server.Core.Repo

type Endpoint = Giraffe.EndpointRouting.Routers.Endpoint

[<AutoOpen>]
module Mod =
    let public get_exception_handler (env: IWebHostEnvironment) : Exception -> ILogger -> HttpHandler =
        fun (ex: Exception) (logger: ILogger) ->
            logger.LogError(ex, "An unhandled exception has occurred while executing the request.")
            
            let user_facing_msg =
                match env.IsDevelopment() with
                | true -> ex.Message
                | false -> "An unknown error occurred." 
            clearResponse >=> setStatusCode 500 >=> text user_facing_msg
    
    let public index_view_handler (resume_repo: ResumeRepo) (tailor_repo: TailorRepo) (auth: AuthInfo) (owner: Guid) : HttpHandler =
        fun (next: HttpFunc) (ctx: HttpContext) ->
            task {
                let! contact = resume_repo.GetContact ctx.RequestAborted owner
                let! runs = tailor_repo.ListRuns ctx.RequestAborted owner
                return! htmlView (Views.Home.index (Some auth) contact (Handlers.Tailor.run_links runs None)) next ctx
            }
            
    
    let public get_endpoints (resolved: ResolvedServices) : Endpoint list =
        [
            GET [
                route "/" (for_user resolved.UserRepo (fun auth owner -> index_view_handler resolved.ResumeRepo resolved.TailorRepo auth owner))
                |> configureEndpoint _.WithName("Index").WithSummary("Home page")
                |> addOpenApiSimple<unit, string>
            ]
        ]
