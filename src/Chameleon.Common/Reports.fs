namespace Chameleon.Common.Types

/// The applicant tracking systems the ATS check reports on.
type AtsSystemId =
    | Workday
    | Taleo
    | Icims
    | Greenhouse
    | Lever
    | SuccessFactors

module AtsSystemId =
    let name (system: AtsSystemId) : string =
        match system with
        | Workday -> "Workday"
        | Taleo -> "Taleo"
        | Icims -> "iCIMS"
        | Greenhouse -> "Greenhouse"
        | Lever -> "Lever"
        | SuccessFactors -> "SuccessFactors"

    let vendor (system: AtsSystemId) : string =
        match system with
        | Workday -> "Workday Inc."
        | Taleo -> "Oracle Taleo"
        | Icims -> "iCIMS"
        | Greenhouse -> "Greenhouse Software"
        | Lever -> "Lever (by Employ)"
        | SuccessFactors -> "SAP SuccessFactors"

/// One category of a system's score, out of 100.
type AtsAssessment =
    { Score: int
      Notes: string list }

/// `Dropped` are keywords the source resume has but the tailored one left out.
type AtsKeywords =
    { Score: int
      Matched: string list
      Dropped: string list
      Missing: string list }

type AtsSections =
    { Score: int
      Present: string list
      Missing: string list }

type AtsSystemResult =
    { System: AtsSystemId
      Score: int
      Passes: bool
      Formatting: AtsAssessment
      Keywords: AtsKeywords
      Sections: AtsSections
      Experience: AtsAssessment
      Education: AtsAssessment
      Suggestions: string list }

module AtsSystemResult =
    /// The five category scores, in the order the radar draws them.
    let sub_scores (result: AtsSystemResult) : (string * int) list =
        [ "Formatting", result.Formatting.Score
          "Keywords", result.Keywords.Score
          "Sections", result.Sections.Score
          "Experience", result.Experience.Score
          "Education", result.Education.Score ]

type AtsReport =
    { Systems: AtsSystemResult list
      /// Made-up figures, not a real scan.
      Sample: bool
      /// The model could not be used, so the backup rules scored this.
      ByRules: bool }

[<RequireQualifiedAccess>]
type AtsRating =
    | Excellent
    | Good
    | NeedsWork

module AtsRating =
    let of_score (score: int) : AtsRating =
        if score >= 80 then AtsRating.Excellent
        elif score >= 70 then AtsRating.Good
        else AtsRating.NeedsWork

[<RequireQualifiedAccess>]
type TextClass =
    | Ai
    | Mixed
    | Human

module TextClass =
    let of_probability (ai_probability: float) : TextClass =
        if ai_probability >= 0.65 then TextClass.Ai
        elif ai_probability <= 0.35 then TextClass.Human
        else TextClass.Mixed

type DetectorSentence =
    { Text: string
      AiProbability: float
      Perplexity: float
      /// The last sentence of its paragraph, so the letter can be laid out again.
      EndsParagraph: bool }

type ClassProbabilities =
    { Ai: float
      Mixed: float
      Human: float }

type DetectorReport =
    { Predicted: TextClass
      Probabilities: ClassProbabilities
      AverageAiProbability: float
      FullyAiProbability: float
      Message: string
      Sentences: DetectorSentence list
      /// Made-up figures, not a real detection.
      Sample: bool }
