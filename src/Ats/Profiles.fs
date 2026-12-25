/// The six systems (`engine/scorer/profiles/*.ts`). The weights, thresholds and quirks are the source author's
/// estimates, not the vendors' algorithms.
module Ats.Profiles

open System.Text.RegularExpressions
open Ats.Types
open Ats.Text

let private hit (penalty: int) (message: string) : QuirkHit option =
    Some { Penalty = penalty; Message = message }

let private quirk (id: string) (check: ScoringInput -> QuirkHit option) : Quirk = { Id = id; Check = check }

let private standard = [ "contact"; "experience"; "education"; "skills" ]

// section names are compared as given, capitals included
let private has (input: ScoringInput) (section: string) : bool =
    List.contains section input.ResumeSections

let private missing (input: ScoringInput) : string list =
    standard |> List.filter (not << has input)

let private weights formatting keywords sections experience education quantification : Weights =
    { Formatting = formatting
      Keywords = keywords
      Sections = sections
      Experience = experience
      Education = education
      Quantification = quantification }

let private workday : Profile =
    { Name = "Workday"
      Vendor = "Workday, Inc."
      Strictness = 0.9
      Strategy = Exact
      Weights = weights 0.25 0.3 0.15 0.15 0.1 0.05
      RequiredSections = standard
      Quirks =
        [ quirk "workday-header-format" (fun input ->
              if (input.ResumeSections |> List.filter ((=) "unknown")).Length > 2 then
                  hit 5 "multiple unrecognized section headers. Workday expects standard names like \"Experience\", \"Education\", \"Skills\"."
              else None)
          quirk "workday-page-limit" (fun input ->
              if input.PageCount > 2 then
                  hit 8 $"resume is {input.PageCount} pages. Workday may truncate content beyond page 2."
              else None) ]
      PassingScore = 70 }

let private taleo : Profile =
    { Name = "Taleo"
      Vendor = "Oracle Corporation"
      Strictness = 0.85
      Strategy = Exact
      Weights = weights 0.2 0.35 0.15 0.15 0.1 0.05
      RequiredSections = standard
      Quirks =
        [ quirk "taleo-keyword-density" (fun input ->
              // any non-empty job counts here, white space included
              let hasJob = input.JobDescription |> Option.exists (fun job -> job <> "")
              if hasJob && input.ResumeSkills.Length < 5 then
                  hit 10 "very few skills detected. Taleo relies heavily on keyword matching. ensure your resume lists relevant skills explicitly."
              else None)
          quirk "taleo-section-headers" (fun input ->
              let absent = missing input
              if absent.Length > 1 then
                  let names = String.concat ", " absent
                  hit 8 $"missing standard sections: {names}. Taleo requires clearly labeled sections."
              else None) ]
      PassingScore = 65 }

let private year = Regex($"{wordStart}(19|20)[0-9]{{2}}{wordEnd}")

let private successFactors : Profile =
    { Name = "SuccessFactors"
      Vendor = "SAP SE"
      Strictness = 0.85
      Strategy = Exact
      Weights = weights 0.25 0.25 0.2 0.15 0.1 0.05
      RequiredSections = standard
      Quirks =
        [ quirk "sf-structured-data" (fun input ->
              if not (year.IsMatch input.ResumeText) then
                  hit 10 "no dates detected. SuccessFactors requires structured date fields for each position."
              elif input.ExperienceBullets.IsEmpty then
                  hit 8 "no clear experience entries detected. SuccessFactors needs structured employer/title/date fields."
              else None)
          quirk "sf-section-structure" (fun input ->
              let absent = missing input
              if absent.IsEmpty then None
              else
                  let names = String.concat ", " absent
                  hit (absent.Length * 5) $"missing sections: {names}. SuccessFactors requires structured sections for field mapping.") ]
      PassingScore = 65 }

let private icims : Profile =
    { Name = "iCIMS"
      Vendor = "iCIMS, Inc."
      Strictness = 0.6
      Strategy = Fuzzy
      Weights = weights 0.15 0.3 0.15 0.2 0.1 0.1
      RequiredSections = [ "contact"; "experience"; "education" ]
      Quirks =
        [ quirk "icims-skills-taxonomy" (fun input ->
              if input.ResumeSkills.Length >= 10 then
                  hit -5 "comprehensive skills list detected. iCIMS skill taxonomy matching benefits from detailed skill listings."
              else None) ]
      PassingScore = 60 }

let private measured =
    Regex(
        $@"[0-9]+%%|\$[0-9,]+|[0-9]+[{jsSpace}]*(?:x|times)",
        RegexOptions.IgnoreCase ||| RegexOptions.CultureInvariant
    )

let private greenhouse : Profile =
    { Name = "Greenhouse"
      Vendor = "Greenhouse Software"
      Strictness = 0.4
      Strategy = Semantic
      Weights = weights 0.1 0.25 0.1 0.25 0.1 0.2
      RequiredSections = [ "experience"; "education" ]
      Quirks =
        [ quirk "greenhouse-quantification" (fun input ->
              let measurable = input.ExperienceBullets |> List.filter measured.IsMatch |> List.length
              if float measurable / float (max 1 input.ExperienceBullets.Length) >= 0.4 then
                  hit -8 "strong quantification in experience bullets. Greenhouse scorecards reward measurable impact."
              else None)
          quirk "greenhouse-projects" (fun input ->
              if has input "projects" then
                  hit -3 "projects section detected. Greenhouse hiring managers value seeing project work."
              else None) ]
      PassingScore = 55 }

let private lever : Profile =
    { Name = "Lever"
      Vendor = "Lever (Employ Inc.)"
      Strictness = 0.35
      Strategy = Semantic
      Weights = weights 0.08 0.22 0.1 0.3 0.1 0.2
      RequiredSections = [ "experience" ]
      Quirks =
        [ quirk "lever-narrative" (fun input ->
              let average =
                  if input.ExperienceBullets.IsEmpty then 0.0
                  else input.ExperienceBullets |> List.averageBy (fun bullet -> float bullet.Length)
              if average >= 60.0 && average <= 150.0 then
                  hit -5 "well-detailed experience descriptions. Lever contextual matching works best with descriptive bullets."
              else None)
          quirk "lever-summary" (fun input ->
              if has input "summary" then
                  hit -3 "professional summary detected. Lever CRM uses this for candidate context."
              else None) ]
      PassingScore = 50 }

/// In the order the source reports them.
let all : Profile list = [ workday; taleo; successFactors; icims; greenhouse; lever ]
