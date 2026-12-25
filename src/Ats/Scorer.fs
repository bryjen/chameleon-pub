/// The weighted total, the pass flag and the rule-based suggestions (`engine/scorer/engine.ts`).
module Ats.Scorer

open System.Text.RegularExpressions
open Ats.Types
open Ats.Text
open Ats.Dimensions
open Ats.Keywords

let private breakdown (profile: Profile) (input: ScoringInput) : Breakdown =
    { Formatting = formatting input profile.Strictness
      Keywords = matchKeywords input.ResumeText (defaultArg input.JobDescription "") profile.Strategy
      Sections = sections input.ResumeSections profile.RequiredSections
      Experience = experience input.ExperienceBullets
      Education = education input.EducationText }

let private weighted (weights: Weights) (scores: Breakdown) : float =
    let experience = scores.Experience
    let quantification =
        if experience.TotalBullets > 0 then
            jsRound (float experience.QuantifiedBullets / float experience.TotalBullets * 100.0)
        else 0

    scores.Formatting.Score * weights.Formatting
    + float scores.Keywords.Score * weights.Keywords
    + float scores.Sections.Score * weights.Sections
    + float experience.Score * weights.Experience
    + float scores.Education.Score * weights.Education
    + float quantification * weights.Quantification

let private suggestions (profile: Profile) (scores: Breakdown) (quirks: string list) : Suggestion list =
    let formatting, keywords, experience = scores.Formatting, scores.Keywords, scores.Experience
    let flagged (word: string) = formatting.Issues |> List.exists (fun issue -> issue.Contains word)

    [ if formatting.Score < 70.0 then
          if flagged "multi-column" then "switch to a single-column resume layout for better ATS parsing"
          if flagged "tables" then "remove tables and use plain text formatting instead"
          if flagged "images" then "remove images, logos, and graphics from your resume"

      if keywords.Score < 60 && not keywords.Missing.IsEmpty then
          let top = keywords.Missing |> List.truncate 5 |> String.concat ", "
          $"add these missing keywords from the job description: {top}"
          if profile.Strategy = Exact then
              $"{profile.Name} uses exact keyword matching. use the exact terms from the job posting, not synonyms."

      if not scores.Sections.Missing.IsEmpty then
          let names = String.concat ", " scores.Sections.Missing
          $"add missing sections: {names}. {profile.Name} requires these for proper parsing."

      if experience.TotalBullets > 0 then
          let total = float experience.TotalBullets
          if float experience.QuantifiedBullets / total < 0.3 then
              "add more quantified achievements (numbers, percentages, dollar amounts) to your experience bullets"
          if float experience.ActionVerbCount / total < 0.5 then
              "start more bullet points with strong action verbs (led, developed, increased, delivered)"
      else
          "add detailed experience bullets with measurable achievements"

      if scores.Education.Score < 50 then
          "ensure your education section includes degree type, institution, and graduation date"

      yield! quirks ]
    |> List.map Plain

let scoreAgainst (profile: Profile) (input: ScoringInput) : ScoreResult =
    let scores = breakdown profile input
    let hits = profile.Quirks |> List.choose (fun quirk -> quirk.Check input)
    let adjustment = -(hits |> List.sumBy (fun hit -> hit.Penalty))
    let overall = max 0 (min 100 (jsRound (weighted profile.Weights scores + float adjustment)))

    { System = profile.Name
      Vendor = profile.Vendor
      OverallScore = overall
      PassesFilter = overall >= profile.PassingScore
      Breakdown = scores
      Suggestions = suggestions profile scores [ for hit in hits -> hit.Message ] }

/// Every system's score, from the rules alone. Pure.
let scoreRules (input: ScoringInput) : ScoreResult list =
    [ for profile in Ats.Profiles.all -> scoreAgainst profile input ]

let private canonicalNames = [ "Workday"; "Taleo"; "iCIMS"; "Greenhouse"; "Lever"; "SuccessFactors" ]
let private notLetter = Regex("[^a-z]")

/// "Oracle Taleo" and the like become the system's plain name; anything else is left as it is.
let canonicalSystem (name: string) : string =
    let flat = notLetter.Replace(jsLower name, "")
    canonicalNames
    |> List.tryFind (fun canonical -> flat.Contains(jsLower canonical))
    |> Option.defaultValue name
