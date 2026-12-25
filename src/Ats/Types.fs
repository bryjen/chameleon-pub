/// The flat input the scorer reads and the figures it returns, field for field as in the TypeScript
/// (`engine/scorer/types.ts`).
module Ats.Types

open System
open System.Threading
open System.Threading.Tasks

type ScoringInput =
    { ResumeText: string
      ResumeSkills: string list
      ResumeSections: string list
      ExperienceBullets: string list
      EducationText: string
      HasMultipleColumns: bool
      HasTables: bool
      HasImages: bool
      PageCount: int
      WordCount: int
      JobDescription: string option }

/// How a system matches keywords.
type Strategy =
    | Exact
    | Fuzzy
    | Semantic

type FormattingResult =
    { /// Not rounded.
      Score: float
      Issues: string list
      Details: string list }

type KeywordResult =
    { Score: int
      Matched: string list
      Missing: string list
      SynonymMatched: string list }

type SectionResult =
    { Score: int
      Present: string list
      Missing: string list }

type ExperienceResult =
    { Score: int
      QuantifiedBullets: int
      TotalBullets: int
      ActionVerbCount: int
      Highlights: string list }

type EducationResult =
    { Score: int
      Notes: string list }

type Breakdown =
    { Formatting: FormattingResult
      Keywords: KeywordResult
      Sections: SectionResult
      Experience: ExperienceResult
      Education: EducationResult }

type Impact =
    | Critical
    | High
    | Medium
    | Low

type Suggestion =
    | Plain of string
    | Structured of
        {| Summary: string
           Details: string list
           Impact: Impact
           Platforms: string list |}

type ScoreResult =
    { System: string
      Vendor: string
      OverallScore: int
      PassesFilter: bool
      Breakdown: Breakdown
      Suggestions: Suggestion list }

type Weights =
    { Formatting: float
      Keywords: float
      Sections: float
      Experience: float
      Education: float
      Quantification: float }

/// What one quirk does to the total. A negative penalty is a bonus.
type QuirkHit = { Penalty: int; Message: string }

type Quirk =
    { /// As in the source.
      Id: string
      Check: ScoringInput -> QuirkHit option }

/// One system, as the source models it.
type Profile =
    { Name: string
      Vendor: string
      Strictness: float
      Strategy: Strategy
      Weights: Weights
      RequiredSections: string list
      Quirks: Quirk list
      PassingScore: int }

/// Which model is asked, and how. No model name appears anywhere else in the library.
type LlmSettings =
    { Model: string
      /// The OpenAI-compatible base URL.
      BaseUrl: string
      ApiKey: string
      Temperature: float
      MaxTokens: int
      Timeout: TimeSpan }

module LlmSettings =
    let defaults : LlmSettings =
        { Model = "DeepSeek-V3.2"
          BaseUrl = ""
          ApiKey = ""
          Temperature = 0.3
          MaxTokens = 8192
          Timeout = TimeSpan.FromSeconds 120.0 }

/// One prompt in, the model's reply out.
type Chat = LlmSettings -> string -> CancellationToken -> Task<string>

/// What a scan tells its caller while it is still going.
type RunEvent =
    | Asking of model: string
    /// Part of an input will not reach the model: `kept` of its `total` characters do.
    | InputCut of what: string * kept: int * total: int
    | Replied of elapsedMs: int64
    /// The model could not be used; the rules answer instead.
    | FellBack of reason: string

type Deps =
    { Chat: Chat
      OnEvent: RunEvent -> unit }

/// A model reply that cannot be used.
exception EngineError of string
