module Chameleon.Server.App

open System
open System.IO
open System.Net.Http
open System.Threading
open System.Threading.Tasks

open Chameleon.Common.Types
open Chameleon.Server.Ai
open Chameleon.Server.Ai.Steps
open Chameleon.Server.Config
open Chameleon.Server.Core.Repo
open Chameleon.Server.Handlers
open Microsoft.AspNetCore.Authentication.Cookies
open Microsoft.AspNetCore.Authentication.Google
open Microsoft.AspNetCore.Authentication.OAuth
open Microsoft.AspNetCore.Builder
open Microsoft.AspNetCore.Cors.Infrastructure
open Microsoft.AspNetCore.Hosting
open Microsoft.AspNetCore.Authentication
open Microsoft.AspNetCore.Http
open System.Security.Claims
open AspNet.Security.OAuth.GitHub
open FsToolkit.ErrorHandling
open Microsoft.Extensions.Configuration
open Microsoft.Extensions.Hosting
open Microsoft.Extensions.Logging
open Microsoft.Extensions.DependencyInjection

open Giraffe
open Giraffe.EndpointRouting
open Giraffe.OpenApi

open Scalar.AspNetCore

open Chameleon.Server.Handlers.Mod


let configure_logging (builder : ILoggingBuilder) : unit =
    builder.AddConsole().AddDebug() |> ignore


/// One user store for the whole process. The in-memory store is shared, so every instance sees the same users.
let private user_repo : UserRepo = UserRepo.InMemory()


/// Only https links are kept: they are rendered into the page, so nothing else is trusted.
let private https_only (value: string) : string option =
    match Uri.TryCreate(value, UriKind.Absolute) with
    | true, uri when uri.Scheme = Uri.UriSchemeHttps -> Some uri.AbsoluteUri
    | _ -> None

let private json_string (element: System.Text.Json.JsonElement) (key: string) : string option =
    match element.ValueKind with
    | System.Text.Json.JsonValueKind.Object ->
        match element.TryGetProperty key with
        | true, value when value.ValueKind = System.Text.Json.JsonValueKind.String -> https_only (value.GetString())
        | _ -> None
    | _ -> None

/// GitHub sends `avatar_url`, Google sends `picture` in its user info.
let private provider_avatar (user: System.Text.Json.JsonElement) (provider: AuthProvider) : string option =
    match provider with
    | Github -> json_string user "avatar_url"
    | Google -> json_string user "picture"

/// The profile page. GitHub's `html_url` is read from the user JSON: the handler's own `urn:github:url` claim is
/// the API address (api.github.com/users/...), not the page. Google's link comes from its `urn:google:profile` claim.
let private provider_profile (user: System.Text.Json.JsonElement) (principal: ClaimsPrincipal) (provider: AuthProvider) : string option =
    match provider with
    | Github -> json_string user "html_url"
    | Google -> principal.FindFirstValue "urn:google:profile" |> Option.ofObj |> Option.bind https_only

module internal Services =
    let private configure_auth (config: IConfiguration) (services: IServiceCollection) : IServiceCollection =
        let create_creating_ticket_callback (provider: AuthProvider) : OAuthCreatingTicketContext -> Task =
            let auth_source_str =
                match provider with
                | Google -> "google"
                | Github -> "github"

            fun (ctx: OAuthCreatingTicketContext) ->
                task {
                    // token modification for downstream processing
                    ctx.Identity.AddClaim(Claim("auth_source", auth_source_str))

                    let email = ctx.Principal.FindFirstValue ClaimTypes.Email
                    // The avatar is in the provider's user JSON; the profile link is a claim the OAuth handler maps.
                    let avatar = provider_avatar ctx.User provider
                    let profile = provider_profile ctx.User ctx.Principal provider
                    // The cookie carries these to every request, so they go on the identity too.
                    avatar |> Option.iter (fun url -> ctx.Identity.AddClaim(Claim("avatar_url", url)))
                    profile |> Option.iter (fun url -> ctx.Identity.AddClaim(Claim("profile_url", url)))

                    let! user_opt = user_repo.TryGetUser CancellationToken.None email |> or_raise
                    match user_opt with
                    | Some existing ->
                        // refresh the avatar and profile link on every sign-in, in case they changed
                        do! user_repo.SetProfile CancellationToken.None existing.Id avatar profile |> or_raise
                        return ()
                    | None ->
                        // persist new user
                        let first_name = ctx.Principal.FindFirstValue ClaimTypes.Name
                        let new_user: User =
                            { Id = Guid.NewGuid()
                              Email = email
                              FirstName = first_name
                              Provider = provider
                              Onboarded = false
                              AvatarUrl = avatar
                              ProfileUrl = profile
                              Portfolio = None
                              LinkedIn = None }
                        do! user_repo.AddUser CancellationToken.None new_user |> or_raise
                        return ()
                }

        services.AddAntiforgery() |> ignore
        services.AddAuthorization() |> ignore

        services
            .AddAuthentication(fun opt ->
                opt.DefaultScheme <- CookieAuthenticationDefaults.AuthenticationScheme
                opt.DefaultChallengeScheme <- GoogleDefaults.AuthenticationScheme)
            .AddCookie(fun opt ->
                opt.LoginPath <- "/login"
                opt.Cookie.HttpOnly <- true
                opt.Cookie.SecurePolicy <- CookieSecurePolicy.Always
                opt.Cookie.SameSite <- SameSiteMode.Lax)
            .AddGoogle(fun opt ->
                opt.SaveTokens <- true
                opt.ClientId <- config["Authentication:Google:ClientId"]
                opt.ClientSecret <- config["Authentication:Google:ClientSecret"]
                opt.Events.OnCreatingTicket <- Func<OAuthCreatingTicketContext, Task>(create_creating_ticket_callback AuthProvider.Google)
                opt.CallbackPath <- "/signin-google")
            .AddGitHub(fun opt ->
                opt.SaveTokens <- true
                opt.ClientId <- config["Authentication:Github:ClientId"]
                opt.ClientSecret <- config["Authentication:Github:ClientSecret"]
                opt.Events.OnCreatingTicket <- Func<OAuthCreatingTicketContext, Task>(create_creating_ticket_callback AuthProvider.Github)
                opt.CallbackPath <- "/signin-github")
        |> ignore
        services

    // "general" configure callback, for stuff that isn't or can't be grouped
    let private configure_general (services: IServiceCollection) : IServiceCollection =
        services.AddCors() |> ignore
        services.AddGiraffe() |> ignore
        services.AddOpenApi() |> ignore
        // Behind the Cloudflare tunnel the app sees plain HTTP from the tunnel's address. Trust the
        // X-Forwarded-Proto/For headers from any proxy, so the scheme is https and HTTPS redirects and
        // OAuth callbacks use the public address. Safe only while the container is reachable through the tunnel alone.
        services.Configure<ForwardedHeadersOptions>(fun (o: ForwardedHeadersOptions) ->
            o.ForwardedHeaders <- Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedFor ||| Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedProto
            o.KnownIPNetworks.Clear()
            o.KnownProxies.Clear()) |> ignore
        services

    let configure (config: IConfiguration) (services : IServiceCollection) : unit =
        let version = config["InstanceInfo:Version"]
        if not (String.IsNullOrWhiteSpace version) then Chameleon.Server.Config.instance_version <- version
        let repo_url = config["InstanceInfo:RepoUrl"]
        if not (String.IsNullOrWhiteSpace repo_url) then Chameleon.Server.Config.instance_repo_url <- repo_url
        services |> (configure_general >> (configure_auth config) >> ignore)

        
module internal App =
    let private configure_cors (app : IApplicationBuilder) : IApplicationBuilder =
        let build_cors_policy (builder : CorsPolicyBuilder) =
            builder
                .WithOrigins(
                    "http://localhost:5000",
                    "https://localhost:5001")
               .AllowAnyMethod()
               .AllowAnyHeader()
               |> ignore
        
        app.UseCors(build_cors_policy) |> ignore
        app
        
    let rec configure (app : IApplicationBuilder) : unit =
        // First, so the scheme and client address are right for the HTTPS redirect, cookies and OAuth.
        app.UseForwardedHeaders() |> ignore
        let env = app.ApplicationServices.GetService<IWebHostEnvironment>()
        match env.IsDevelopment() with
        | true  ->
            app.UseDeveloperExceptionPage()
        | false ->
            let error_handler = get_exception_handler env
            app.UseGiraffeErrorHandler(error_handler).UseHttpsRedirection()
        |> ignore
        
        let config = app.ApplicationServices.GetRequiredService<IConfiguration>()
        let resolved = get_resolved_services config
        
        app
        |> configure_cors
        |> _.UseStaticFiles(StaticFileOptions(
            OnPrepareResponse = fun ctx ->
                ctx.Context.Response.Headers.CacheControl <- "no-cache"))
        |> _.UseRouting()
        |> _.UseAuthentication()
        |> _.UseAuthorization()
        |> _.UseEndpoints(fun e ->
            e.MapGiraffeEndpoints(get_endpoints resolved)
            e.MapOpenApi() |> ignore
            e.MapScalarApiReference() |> ignore)
        // Reached only when no route or static file matched.
        |> _.UseGiraffe(missing)
        ()
    and get_resolved_services (config: IConfiguration) : ResolvedServices =
        // The two sets of steps are built here, once. A run picks one from its own settings.
        let live = Live.steps (AiConfig.From config) (HumanizerConfig.From config)
        let steps_for (run_config: TailorConfig) : TailorSteps =
            match run_config.Mode with
            | Fake -> Canned.steps
            | Real -> live
        let live_review = Evaluate.live (AiConfig.From config)
        let review_for (run_config: TailorConfig) : Evaluate.Reviewer =
            match run_config.Mode with
            | Fake -> Evaluate.canned
            | Real -> live_review
        let live_scan =
            // the scanner gives up after its own timeout, which is longer than HttpClient's default
            let http = new HttpClient(Timeout = Timeout.InfiniteTimeSpan)
            let deps: global.Ats.Types.Deps =
                { Chat = global.Ats.Llm.openAiCompatible http
                  // each scan passes its own
                  OnEvent = ignore }
            Ats.live deps (AtsConfig.From config).Llm
        let scan_for (run_config: TailorConfig) : Ats.AtsScanner =
            match run_config.Mode with
            | Fake -> Ats.canned
            | Real -> live_scan
        // Canned whatever the run's mode: the detector has no live version wired in.
        let detect_for (_: TailorConfig) : Detector.Detector option = Some Detector.canned
        { UserRepo = user_repo
          ResumeRepo = ResumeRepo.InMemory user_repo
          TailorRepo = TailorRepo.InMemory()
          AtsRepo = AtsRepo.InMemory()
          StepsFor = steps_for
          ReviewFor = review_for
          ScanFor = scan_for
          DetectFor = detect_for
          Latex = LatexConfig.From config }
    and get_endpoints (resolved: ResolvedServices) : Endpoint list =
        List.concat [
#if DEBUG
            Test.get_endpoints
#endif
            Auth.get_endpoints resolved
            Onboarding.get_endpoints resolved
            Account.get_endpoints resolved
            Tailor.get_endpoints resolved
            Edit.get_endpoints resolved
            Review.get_endpoints resolved
            Handlers.Mod.get_endpoints resolved
        ]
        
        
[<EntryPoint>]
let main args =
    let contentRoot = Directory.GetCurrentDirectory()
    let webRoot     = Path.Combine(contentRoot, "WebRoot")
    Host.CreateDefaultBuilder(args)
        .ConfigureWebHostDefaults(
            fun builder ->
                builder
                |> _.UseContentRoot(contentRoot)
                |> _.UseWebRoot(webRoot)
                |> _.Configure(App.configure)
                |> _.ConfigureServices(fun ctx services -> Services.configure ctx.Configuration services)
                |> _.ConfigureLogging(configure_logging)
                |> ignore)
        .Build()
        .Run()
    0
