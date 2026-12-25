module Chameleon.Server.Tests.AuthTests

open NUnit.Framework
open Swensen.Unquote

open System
open System.Security.Claims
open System.Threading
open Giraffe.ViewEngine
open Microsoft.AspNetCore.Http
open Chameleon.Common.Types
open Chameleon.Server
open Chameleon.Server.Core.Extensions
open Chameleon.Server.Core.Repo

let private ct = CancellationToken.None

/// A request whose cookie says `auth_source` is `source`, with the claims the OAuth callback adds.
let private signed_in (source: string) : HttpContext =
    let ctx = DefaultHttpContext()
    let claims =
        [ Claim(ClaimTypes.NameIdentifier, "provider-id-123")
          Claim(ClaimTypes.Email, "ada@example.com")
          Claim(ClaimTypes.Name, "Ada")
          Claim("auth_source", source) ]
    ctx.User <- ClaimsPrincipal(ClaimsIdentity(claims, "test"))
    ctx

let private new_user (email: string) : User =
    { Id = Guid.NewGuid()
      Email = email
      FirstName = "Test"
      Provider = Google
      Onboarded = false
      AvatarUrl = None
      ProfileUrl = None
      Portfolio = None
      LinkedIn = None }

let private run_for_test () : TailorRun =
    { Id = Guid.NewGuid()
      JobDescription = "Build software."
      Config = TailorConfig.initial
      Docs = None
      Events = [] }

[<Test>]
let ``the auth cookie claims become an AuthInfo`` () =
    let info = (signed_in "github").TryExtractAuthInfo()
    test <@ info.IsSome @>
    test <@ info.Value.Email = "ada@example.com" @>
    test <@ info.Value.FirstName = "Ada" @>
    test <@ info.Value.Provider = Github @>

[<Test>]
let ``the avatar and profile claims become the AuthInfo links`` () =
    let ctx = signed_in "github"
    let identity = ctx.User.Identity :?> ClaimsIdentity
    identity.AddClaim(Claim("avatar_url", "https://avatars.example.com/ada.png"))
    identity.AddClaim(Claim("profile_url", "https://github.com/ada"))
    let info = ctx.TryExtractAuthInfo().Value
    test <@ info.AvatarUrl = Some "https://avatars.example.com/ada.png" @>
    test <@ info.ProfileUrl = Some "https://github.com/ada" @>

[<Test>]
let ``without those claims the links are None`` () =
    let info = (signed_in "google").TryExtractAuthInfo().Value
    test <@ info.AvatarUrl.IsNone && info.ProfileUrl.IsNone @>

[<Test>]
let ``a request with no signed-in user has no AuthInfo`` () =
    test <@ (DefaultHttpContext()).TryExtractAuthInfo().IsNone @>

[<Test>]
let ``an unknown auth source is not accepted`` () =
    test <@ (signed_in "twitter").TryExtractAuthInfo().IsNone @>

[<Test>]
let ``a user is found by email ignoring case and spaces`` () =
    let repo = UserRepo.InMemory()
    let user = new_user "  Found.Me@Example.com "
    (repo.AddUser ct user).Result |> ignore
    let found = (repo.TryGetUser ct "found.me@example.com").Result
    test <@ found = Ok (Some user) @>

[<Test>]
let ``a new user is not onboarded until the welcome screen is done`` () =
    let repo = UserRepo.InMemory()
    let user = new_user "welcome@example.com"
    (repo.AddUser ct user).Result |> ignore
    (repo.SetOnboarded ct user.Id).Result |> ignore
    let after = (repo.TryGetUserById ct user.Id).Result
    test <@ after = Ok (Some { user with Onboarded = true }) @>

[<Test>]
let ``setting onboarded for an unknown user is an error`` () =
    let result = (UserRepo.InMemory().SetOnboarded ct (Guid.NewGuid())).Result
    test <@ Result.isError result @>

[<Test>]
let ``a run is only visible to the user who started it`` () =
    let repo = TailorRepo.InMemory()
    let ada = Guid.NewGuid()
    let grace = Guid.NewGuid()
    let run = run_for_test ()
    (repo.AddRun ct ada run).Wait()
    test <@ (repo.TryGetRun ct ada run.Id).Result = Some run @>
    test <@ (repo.TryGetRun ct grace run.Id).Result = None @>
    test <@ (repo.ListRuns ct ada).Result |> List.exists (fun r -> r.Id = run.Id) @>
    test <@ (repo.ListRuns ct grace).Result |> List.exists (fun r -> r.Id = run.Id) |> not @>

[<Test>]
let ``the header shows a log-out form when signed in and a log-in link when not`` () =
    let auth: AuthInfo =
        { Id = "provider-id-123"
          Email = "ada@example.com"
          FirstName = "Ada"
          Provider = Github
          AvatarUrl = Some "https://avatars.example.com/ada.png"
          ProfileUrl = Some "https://github.com/ada" }
    let signed = Views.Layout.header (Some auth) |> RenderView.AsString.htmlNode
    let anonymous = Views.Layout.header None |> RenderView.AsString.htmlNode
    test <@ signed.Contains "action=\"/logout\"" @>
    test <@ signed.Contains "Ada" @>
    test <@ not (anonymous.Contains "/logout") @>
    test <@ anonymous.Contains "href=\"/login\"" @>

[<Test>]
let ``the header shows the provider picture and links the name to the profile`` () =
    let auth: AuthInfo =
        { Id = "provider-id-123"
          Email = "ada@example.com"
          FirstName = "Ada"
          Provider = Github
          AvatarUrl = Some "https://avatars.example.com/ada.png"
          ProfileUrl = Some "https://github.com/ada" }
    let html = Views.Layout.header (Some auth) |> RenderView.AsString.htmlNode
    test <@ html.Contains "src=\"https://avatars.example.com/ada.png\"" @>
    test <@ html.Contains "referrerpolicy=\"no-referrer\"" @>
    test <@ html.Contains "href=\"https://github.com/ada\"" @>

[<Test>]
let ``without a picture the header shows the first letter of the name`` () =
    let auth: AuthInfo =
        { Id = "provider-id-123"
          Email = "ada@example.com"
          FirstName = "ada"
          Provider = Google
          AvatarUrl = None
          ProfileUrl = None }
    let html = Views.Layout.header (Some auth) |> RenderView.AsString.htmlNode
    test <@ not (html.Contains "<img") @>
    test <@ html.Contains ">A<" @>

[<Test>]
let ``the avatar opens a menu with Account and Log out`` () =
    let auth: AuthInfo =
        { Id = "provider-id-123"
          Email = "ada@example.com"
          FirstName = "Ada"
          Provider = Github
          AvatarUrl = None
          ProfileUrl = None }
    let html = Views.Layout.header (Some auth) |> RenderView.AsString.htmlNode
    test <@ html.Contains "<details" @>
    test <@ html.Contains "href=\"/account\"" @>
    test <@ html.Contains ">Account<" @>
    test <@ html.Contains ">Log out<" @>

[<Test>]
let ``the account page shows the signed-in details`` () =
    let auth: AuthInfo =
        { Id = "provider-id-123"
          Email = "ada@example.com"
          FirstName = "Ada"
          Provider = Github
          AvatarUrl = None
          ProfileUrl = Some "https://github.com/ada" }
    let html = Views.Account.page auth |> RenderView.AsString.htmlNode
    test <@ html.Contains "ada@example.com" @>
    test <@ html.Contains "GitHub" @>
    test <@ html.Contains "href=\"https://github.com/ada\"" @>

[<Test>]
let ``the login page offers Google and GitHub and loads the dither script`` () =
    let html = Views.Auth.login |> RenderView.AsString.htmlNode
    test <@ html.Contains "href=\"/login/google\"" @>
    test <@ html.Contains "href=\"/login/github\"" @>
    test <@ html.Contains "src=\"/login-dither.js\"" @>
    test <@ html.Contains "id=\"bg\"" @>
    test <@ not (html.Contains "New here?") @>

// ---- onboarding ----

let private draft (name: string) (portfolio: string) (linkedin: string) : Chameleon.Common.Types.OnboardingDraft =
    { FullName = name; Portfolio = portfolio; LinkedIn = linkedin }

[<Test>]
let ``onboarding requires a full name`` () =
    match Chameleon.Server.Handlers.Onboarding.validate_onboarding (draft "   " "" "") with
    | Result.Error errors -> test <@ errors = [ "Enter your full name." ] @>
    | Ok _ -> failwith "a blank name should not validate"

[<Test>]
let ``onboarding trims the name and treats blank links as none`` () =
    match Chameleon.Server.Handlers.Onboarding.validate_onboarding (draft "  Ada Lovelace  " "  " "") with
    | Ok details ->
        test <@ details.FullName = "Ada Lovelace" @>
        test <@ details.Portfolio = None @>
        test <@ details.LinkedIn = None @>
    | Result.Error errors -> failwithf "expected success, got %A" errors

[<Test>]
let ``onboarding accepts https links and rejects anything else`` () =
    match Chameleon.Server.Handlers.Onboarding.validate_onboarding (draft "Ada" "https://ada.dev" "https://linkedin.com/in/ada") with
    | Ok details ->
        test <@ details.Portfolio = Some "https://ada.dev" @>
        test <@ details.LinkedIn = Some "https://linkedin.com/in/ada" @>
    | Result.Error errors -> failwithf "expected success, got %A" errors

    for bad in [ "http://ada.dev"; "javascript:alert(1)"; "ada.dev"; "ftp://ada.dev" ] do
        match Chameleon.Server.Handlers.Onboarding.validate_onboarding (draft "Ada" bad "") with
        | Result.Error [ message ] -> test <@ message = "Portfolio website must be a full https:// address, or left blank." @>
        | other -> failwithf "%s should be rejected, got %A" bad other

[<Test>]
let ``onboarding rejects a name longer than 100 characters`` () =
    match Chameleon.Server.Handlers.Onboarding.validate_onboarding (draft (String.replicate 101 "a") "" "") with
    | Result.Error [ message ] -> test <@ message = "Full name must be 100 characters or fewer." @>
    | other -> failwithf "expected one error, got %A" other

[<Test>]
let ``saving details stores them without setting the onboarded flag`` () =
    let repo = UserRepo.InMemory()
    let ct = System.Threading.CancellationToken.None
    let user = new_user "details@example.com"
    (repo.AddUser ct user).Result |> ignore

    (repo.SetDetails ct user.Id "Ada Lovelace" (Some "https://ada.dev") None).Result |> ignore

    let saved = (repo.TryGetUserById ct user.Id).Result |> Result.defaultValue None
    test <@ saved.IsSome @>
    test <@ saved.Value.FirstName = "Ada Lovelace" @>
    test <@ saved.Value.Portfolio = Some "https://ada.dev" @>
    test <@ saved.Value.LinkedIn = None @>
    test <@ saved.Value.Onboarded = false @>

[<Test>]
let ``the profile step is pre-filled, read-only on email, and carries the token`` () =
    let auth : AuthInfo =
        { Id = "1"; Email = "ada@example.com"; FirstName = "Ada"; Provider = Google; AvatarUrl = None; ProfileUrl = None }
    let html =
        Views.Onboarding.profile auth "tok-123" (draft "Ada Lovelace" "https://ada.dev" "") [] |> RenderView.AsString.htmlNode
    test <@ html.Contains "value=\"Ada Lovelace\"" @>
    test <@ html.Contains "value=\"ada@example.com\"" @>
    test <@ html.Contains "readonly" @>
    test <@ html.Contains "name=\"__RequestVerificationToken\" value=\"tok-123\"" @>
    test <@ html.Contains "action=\"/onboarding\"" @>
    test <@ not (html.Contains "role=\"alert\"") @>

[<Test>]
let ``the profile step lists validation errors`` () =
    let auth : AuthInfo =
        { Id = "1"; Email = "ada@example.com"; FirstName = "Ada"; Provider = Google; AvatarUrl = None; ProfileUrl = None }
    let html =
        Views.Onboarding.profile auth "t" (draft "" "http://x" "") [ "Enter your full name." ] |> RenderView.AsString.htmlNode
    test <@ html.Contains "Enter your full name." @>
    test <@ html.Contains "role=\"alert\"" @>

[<Test>]
let ``the demo step shows the notice and completes onboarding`` () =
    let html = Views.Onboarding.demo "tok" |> RenderView.AsString.htmlNode
    test <@ html.Contains "This is only a demo" @>
    test <@ html.Contains "may be wiped whenever the app is redeployed" @>
    test <@ html.Contains "action=\"/onboarding/complete\"" @>
    test <@ html.Contains "name=\"__RequestVerificationToken\" value=\"tok\"" @>

[<Test>]
let ``the header shows the demo badge and the instance version left of the account menu`` () =
    Chameleon.Server.Config.instance_version <- "v0.0.1"
    let html = Views.Layout.header None |> RenderView.AsString.htmlNode
    test <@ html.Contains ">demo<" @>
    test <@ html.Contains ">v0.0.1<" @>
    test <@ html.IndexOf(">demo<") < html.IndexOf("Log in") @>

[<Test>]
let ``the header has a GitHub button between the badges and the account menu`` () =
    let html = Views.Layout.header None |> RenderView.AsString.htmlNode
    test <@ html.Contains "href=\"https://github.com/example/chameleon\"" @>
    test <@ html.Contains "View the project on GitHub" @>
    test <@ html.IndexOf(">demo<") < html.IndexOf("View the project on GitHub") @>
    test <@ html.IndexOf("View the project on GitHub") < html.IndexOf("Log in") @>

[<Test>]
let ``the CV contact comes from the signed-in user, with link schemes dropped`` () =
    let users = UserRepo.InMemory()
    let ct = System.Threading.CancellationToken.None
    let ada =
        { new_user "ada@example.com" with
            FirstName = "Ada Lovelace"
            Portfolio = Some "https://ada.dev/"
            LinkedIn = Some "https://linkedin.com/in/ada"
            ProfileUrl = Some "https://github.com/ada" }
    (users.AddUser ct ada).Result |> ignore
    let resume = ResumeRepo.InMemory users

    let contact = (resume.GetContact ct ada.Id).Result
    test <@ contact.Name = "Ada Lovelace" @>
    test <@ contact.Email = "ada@example.com" @>
    test <@ contact.Links = [ "ada.dev"; "linkedin.com/in/ada"; "github.com/ada" ] @>

[<Test>]
let ``each user gets their own CV contact`` () =
    let users = UserRepo.InMemory()
    let ct = System.Threading.CancellationToken.None
    let ada = { new_user "ada@example.com" with FirstName = "Ada" }
    let grace = { new_user "grace@example.com" with FirstName = "Grace" }
    (users.AddUser ct ada).Result |> ignore
    (users.AddUser ct grace).Result |> ignore
    let resume = ResumeRepo.InMemory users

    test <@ (resume.GetContact ct grace.Id).Result.Name = "Grace" @>
    test <@ (resume.GetContact ct ada.Id).Result.Email = "ada@example.com" @>

[<Test>]
let ``the CV resume is parsed from parcours.txt`` () =
    let resume = Chameleon.Server.Core.Samples.resume

    test <@ resume.Skills.Head.Label = "Languages" @>
    test <@ resume.Skills |> List.exists (fun g -> g.Label = "Spoken Languages") @>

    test <@ resume.Education.Length = 1 @>
    test <@ resume.Education.Head.School = "Example University" @>
    test <@ resume.Education.Head.Degree = "Bachelor of Computer Science" @>
    test <@ resume.Education.Head.Gpa = Some "3.8/4.3" @>

    test <@ resume.Experience.Length = 3 @>
    let first = resume.Experience.Head
    test <@ first.Role = "Software Developer" @>
    test <@ first.Org = "Ridgeline Commerce Ltd." @>
    test <@ first.Location = Some "Toronto, ON" @>
    test <@ first.Arrangement = Some "Full-time" @>
    test <@ first.Dates = { Start = "Mar 2026"; End = "Present" } @>
    test <@ first.Bullets.Length = 3 @>
    test <@ resume.Experience.[2].Role = "Software Developer Intern" @>
    test <@ resume.Experience.[2].Arrangement = Some "Co-op" @>

    test <@ resume.Projects.Length = 4 @>
    test <@ resume.Projects |> List.map (fun p -> p.Name) = [ "Tidewater"; "Kestrel Logs"; "Ledgerly"; "Harbor Inventory" ] @>
    let tidewater = resume.Projects.Head
    test <@ tidewater.Name = "Tidewater" @>
    test <@ tidewater.Dates = { Start = "Jan 2026"; End = "Apr 2026" } @>
    test <@ tidewater.Url = None @>
    test <@ tidewater.Stack |> List.contains "Prisma" @>
    test <@ tidewater.Bullets.Head.StartsWith "Built a shift-scheduling web app" @>
    test <@ resume.Projects |> List.forall (fun p -> p.Bullets |> List.forall (fun b -> not (b.StartsWith "["))) @>

[<Test>]
let ``the canned cover letter is built from the posting and the resume`` () =
    let ctx: Chameleon.Server.Ai.Steps.StepCtx =
        { Log = (fun _ _ -> ())
          Substep = ignore
          Model = Gpt55
          Ct = System.Threading.CancellationToken.None }
    let letter =
        (Chameleon.Server.Ai.Canned.steps.WriteCover ctx CoverSpec.initial Chameleon.Server.Core.Samples.resume Chameleon.Server.Core.Samples.job).Result
    let body = String.concat " " letter.Paragraphs
    test <@ letter.Company = "Lumen Labs" @>
    test <@ letter.Salutation = "Dear Lumen Labs Hiring Team," @>
    test <@ body.Split(' ').Length >= 250 @>
