namespace Chameleon.Common.Types

open System

type DateRange =
    { Start: string
      End: string }

type SkillGroup =
    { Label: string
      Items: string list }

type Experience =
    { Role: string
      Org: string
      Location: string option
      Arrangement: string option
      Dates: DateRange
      Bullets: string list }

type Education =
    { School: string
      Degree: string
      Dates: DateRange
      Gpa: string option
      Notes: string list }

type Project =
    { Name: string
      Url: string option
      Stack: string list
      Dates: DateRange
      Bullets: string list }

type Resume =
    { Skills: SkillGroup list
      Education: Education list
      Experience: Experience list
      Projects: Project list }

type Contact =
    { Name: string
      Email: string
      Phone: string option
      Location: string option
      Links: string list }

/// How long the cover letter body should be. There is a single target for now (see `CoverSpec.initial`).
type CoverSpec =
    { MinWords: int
      MaxWords: int }

type CoverPlan =
    | Skip
    | Write of spec: CoverSpec

type HumanizerStrength =
    | Light
    | Medium
    | Strong

module HumanizerStrength =
    /// Rewrite passes before the translation hops.
    let rewrites (strength: HumanizerStrength) : int =
        match strength with
        | Light -> 1
        | Medium
        | Strong -> 2

/// Who makes a model; the settings panel shows their logo.
type Provider =
    | OpenAI
    | Anthropic
    | DeepSeek

/// The models a run can use. Adding one: a case here, its `Model.id` and `Model.provider`, and its client in `Primitives.chat_client`.
type Model =
    | Sonnet5
    | Gpt55
    | DeepSeekV32

module Model =
    /// What the settings panel offers.
    let all : Model list = [ Gpt55; Sonnet5; DeepSeekV32 ]
    let initial : Model = Gpt55

    /// The Foundry deployment name; also the form value the settings panel posts.
    let id (model: Model) : string =
        match model with
        | Sonnet5 -> "claude-sonnet-5"
        | Gpt55 -> "gpt-5.5"
        | DeepSeekV32 -> "DeepSeek-V3.2"

    let provider (model: Model) : Provider =
        match model with
        | Sonnet5 -> Anthropic
        | Gpt55 -> OpenAI
        | DeepSeekV32 -> DeepSeek

    let try_parse (text: string) : Model option =
        all |> List.tryFind (fun model -> id model = text)

/// Which implementation of the AI steps a run uses. `Fake` is the default: no keys, no cost.
type PipelineMode =
    | Fake
    | Real

/// Generation settings for one run. Stored on the run; this is the source of truth for what the run produces.
type TailorConfig =
    { Cover: CoverPlan
      Humanizer: HumanizerStrength
      Model: Model
      Mode: PipelineMode
      /// Whether the humanizer's output is checked (length sanity, retries) before it is passed on.
      /// Off passes whatever the humanizer returns straight on to the touch-up.
      HumanizerChecks: bool
      /// Whether a model copy-edits the letter after the humanizer. Off keeps the humanizer's text as the final letter.
      LlmTouchup: bool }

module CoverSpec =
    /// A length in words, with 50 either side: 200 is 150 to 250, 300 is 250 to 350.
    let of_words (words: int) : CoverSpec = { MinWords = words - 50; MaxWords = words + 50 }

    /// The lengths the settings panel offers, in words.
    let options : int list = [ 150 .. 50 .. 400 ]

    /// The letter body aims for about 200 words: the writer is told 150 to 250, and anything outside is logged.
    /// The humanizer grows it by roughly 1.5x to 1.75x, so the final letter lands well past that range; check real output.
    let initial : CoverSpec = of_words 200

    /// The middle of the range: the figure the writer is asked to aim for.
    let target_words (spec: CoverSpec) : int = (spec.MinWords + spec.MaxWords) / 2

module TailorConfig =
    let initial : TailorConfig =
        { Cover = Write CoverSpec.initial
          Humanizer = Medium
          Model = Model.initial
          Mode = Fake
          HumanizerChecks = false
          LlmTouchup = true }

    let writes_cover (config: TailorConfig) : bool =
        match config.Cover with
        | Skip -> false
        | Write _ -> true

/// The letter's parts the PDF template places itself. `Paragraphs` is the body only: no greeting, no sign-off.
type CoverLetter =
    { Company: string
      Salutation: string
      Paragraphs: string list }

/// `Text` is the on-page preview. `Resume` is what the PDF renders.
type CvDoc =
    { Text: string
      Resume: Resume }

/// The letter body as it stood after each step, kept so a run can show where the text changed:
/// the writer's draft, then the humanizer's output. The final text (after the touch-up) is the letter itself.
type CoverStages =
    { Draft: string list
      Humanized: string list }

/// `Text` is the final letter. `Draft` and `Humanized` are the same layout with the earlier stages' paragraphs.
type CoverDoc =
    { Text: string
      Draft: string
      Humanized: string
      Letter: CoverLetter }

type TailoredDocs =
    { Cv: CvDoc
      Cover: CoverDoc option }

type DocBlock =
    | Title of text: string
    | Contact of text: string
    | Section of text: string
    | Entry of left: string * right: string
    | Bullets of items: string list
    | Para of text: string

type TailorStep =
    | Raw
    | Humanize
    | Touchup
    | Render
    /// Scoring the tailored resume, and storing the report for the review page.
    | AtsScan

module TailorStep =
    /// The steps a run goes through. Humanize and Touchup only rework the cover letter, so a run without one skips
    /// them; Touchup is also skipped when the run turned it off.
    let for_config (config: TailorConfig) : TailorStep list =
        [ yield Raw
          if TailorConfig.writes_cover config then
              yield Humanize
              if config.LlmTouchup then
                  yield Touchup
          yield Render
          yield AtsScan ]

type StepStatus =
    | Pending
    | Running
    | Done

type LogLevel =
    | Debug
    | Info
    | Warn
    | Error

type TailorLog =
    { ElapsedMs: int
      Level: LogLevel
      Step: TailorStep
      Message: string }

/// When a step ran, in milliseconds since the run started. No end while it is still running.
type StepTime =
    { Step: TailorStep
      StartMs: int
      EndMs: int option }

module StepTime =
    /// Folds one status change into the times: running opens a step, done closes it.
    let apply (times: StepTime list) (step: TailorStep) (status: StepStatus) (elapsed_ms: int) : StepTime list =
        match status with
        | Pending -> times
        | Running -> times @ [ { Step = step; StartMs = elapsed_ms; EndMs = None } ]
        | Done -> times |> List.map (fun time -> if time.Step = step then { time with EndMs = Some elapsed_ms } else time)

/// Figures about a finished cover letter.
type RunStats =
    { Words: int
      Rewrites: int }

type TailorEvent =
    | ClientConnected of steps: (TailorStep * StepStatus) list * current: (TailorStep * int) option * logs: TailorLog list * times: StepTime list
    | StepChanged of step: TailorStep * status: StepStatus * elapsed_ms: int
    | Substep of step: TailorStep * index: int
    | Log of entry: TailorLog
    | Completed of runId: Guid * stats: RunStats option
    | Failed of message: string

type TailorRun =
    { Id: Guid
      JobDescription: string
      Config: TailorConfig
      Docs: TailoredDocs option
      Events: TailorEvent list }

/// The login providers the server accepts.
type AuthProvider =
    | Google
    | Github

/// A signed-in person. Stored by the user repo; `Onboarded` is set once the welcome screen is done.
type User =
    { Id: Guid
      Email: string
      FirstName: string
      Provider: AuthProvider
      Onboarded: bool
      /// The provider's avatar picture, https only. None when the provider did not give one.
      AvatarUrl: string option
      /// The person's profile page on the provider (GitHub html_url, Google profile link), https only.
      ProfileUrl: string option
      /// Portfolio website, entered during onboarding. https only.
      Portfolio: string option
      /// LinkedIn profile, entered during onboarding. https only.
      LinkedIn: string option }

/// What the onboarding form holds as typed, before validation.
type OnboardingDraft =
    { FullName: string
      Portfolio: string
      LinkedIn: string }

/// The basic identity read from the auth cookie. Handlers take this rather than the raw principal.
type AuthInfo =
    { Id: string
      Email: string
      FirstName: string
      Provider: AuthProvider
      AvatarUrl: string option
      ProfileUrl: string option }
