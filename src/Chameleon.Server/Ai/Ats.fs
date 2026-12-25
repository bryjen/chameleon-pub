/// Scores the tailored resume the way applicant tracking systems might: canned figures, or the `Ats` library's.
module Chameleon.Server.Ai.Ats

open System
open System.Threading
open System.Threading.Tasks

open Chameleon.Common.Types
open Chameleon.Server.Pdf
open global.Ats.Types
open global.Ats.Pipeline

/// A record, so the two resumes cannot be passed in the wrong order.
type AtsInput =
    { /// The source resume: what the candidate could have claimed.
      Parcours: Resume
      Job: string
      /// The resume being scanned.
      Tailored: CvDoc }

/// None when the scan gives nothing usable. Each scan reports to the callback it is given.
type AtsScanner = AtsInput -> (RunEvent -> unit) -> CancellationToken -> AtsReport option Task

let private systems = [ Workday; Taleo; Icims; Greenhouse; Lever; SuccessFactors ]

// ---------------------------------------------------------------------------------------------
// The real scan: the structured resume in, the library's figures out
// ---------------------------------------------------------------------------------------------

/// Name and contact line, from the raw text's leading `#` and `>` lines. Empty when it has none.
let private header_lines (text: string) : string list =
    text.Replace("\r", "").Split('\n')
    |> Seq.takeWhile (fun line -> line.StartsWith "# " || line.StartsWith "> ")
    |> Seq.map _.Substring(2)
    |> List.ofSeq

let private bullet_line (bullet: string) = "- " + Escape.plain bullet

let private dated (left: string) (dates: DateRange) = $"{left} {dates.Start} - {dates.End}"

let private education_lines (resume: Resume) : string list =
    [ for education in resume.Education do
          yield dated $"{education.Degree}, {education.School}" education.Dates
          match education.Gpa with
          | Some gpa -> yield $"GPA: {gpa}"
          | None -> ()
          yield! education.Notes |> List.map Escape.plain ]

/// The resume as plain text, with none of the raw view's markup, which would count against formatting.
/// Education comes before experience so the model's cut of a long resume does not remove it.
let private resume_lines (resume: Resume) : string list =
    [ yield "Skills"
      for group in resume.Skills do
          yield group.Label + ": " + String.concat ", " group.Items
      yield "Education"
      yield! education_lines resume
      yield "Experience"
      for experience in resume.Experience do
          yield dated $"{experience.Role}, {experience.Org}" experience.Dates
          yield! experience.Bullets |> List.map bullet_line
      yield "Projects"
      for project in resume.Projects do
          yield
              match project.Stack with
              | [] -> project.Name
              | stack -> project.Name + " " + String.concat ", " stack
          yield! project.Bullets |> List.map bullet_line ]

let internal scoring_input (job: string) (tailored: CvDoc) : ScoringInput =
    let resume = tailored.Resume
    let text = String.concat "\n" (header_lines tailored.Text @ resume_lines resume)
    let words = text.Split((null: char array), StringSplitOptions.RemoveEmptyEntries).Length

    { ResumeText = text
      ResumeSkills = resume.Skills |> List.collect _.Items
      ResumeSections =
        [ yield "contact"
          yield "education"
          if not resume.Experience.IsEmpty then yield "experience"
          if not resume.Skills.IsEmpty then yield "skills"
          if not resume.Projects.IsEmpty then yield "projects" ]
      ExperienceBullets = [ for experience in resume.Experience do yield! experience.Bullets |> List.map Escape.plain ]
      EducationText = String.concat "\n" (education_lines resume)
      // our template has none of these
      HasMultipleColumns = false
      HasTables = false
      HasImages = false
      // the source's own estimate; the compiled PDF is not at hand here
      PageCount = max 1 ((words + 499) / 500)
      WordCount = words
      JobDescription = if String.IsNullOrWhiteSpace job then None else Some job }

/// The job's keywords the source resume has and the scanned one does not, by the system's own way of matching.
let private dropped_keywords (parcours: Resume) (input: ScoringInput) (system: AtsSystemId) : string list =
    match input.JobDescription with
    | None -> []
    | Some job ->
        let profile = global.Ats.Profiles.all |> List.find (fun profile -> profile.Name = AtsSystemId.name system)

        let found (text: string) =
            let result = global.Ats.Keywords.matchKeywords text job profile.Strategy
            result.Matched @ result.SynonymMatched

        let kept = set (found input.ResumeText)

        found (String.concat "\n" (resume_lines parcours))
        |> List.filter (kept.Contains >> not)
        |> List.distinct

let private flatten (suggestion: Suggestion) : string list =
    match suggestion with
    | Plain text -> [ text ]
    | Structured structured -> structured.Summary :: structured.Details

let private headline (suggestion: Suggestion) : string =
    match suggestion with
    | Plain text -> text
    | Structured structured -> structured.Summary

/// Each tab's suggestions. The model writes a few in all, often under one system, and tags each with the systems it
/// is for. One whose tags name no tab shown stays with the system that listed it.
let private suggestions_by_tab (shown: AtsSystemId list) (results: ScoreResult list) : AtsSystemId -> string list =
    let named (names: string list) =
        shown |> List.filter (fun system -> List.contains (AtsSystemId.name system) names)

    let placed =
        [ for result in results do
              for suggestion in result.Suggestions do
                  let tagged =
                      match suggestion with
                      | Plain _ -> []
                      | Structured structured ->
                          named (structured.Platforms |> List.map global.Ats.Scorer.canonicalSystem)

                  let tabs = if tagged.IsEmpty then named [ result.System ] else tagged

                  for tab in tabs do
                      yield tab, suggestion ]

    fun system ->
        placed
        |> List.choose (fun (tab, suggestion) -> if tab = system then Some suggestion else None)
        |> List.distinctBy headline
        |> List.collect flatten

let private to_result
    (parcours: Resume)
    (input: ScoringInput)
    (suggestions: string list)
    (system: AtsSystemId)
    (result: ScoreResult)
    =
    let assessment (score: int) (notes: string list) : AtsAssessment = { Score = score; Notes = notes }
    let breakdown = result.Breakdown

    let keywords: AtsKeywords =
        { Score = breakdown.Keywords.Score
          Matched = List.distinct (breakdown.Keywords.Matched @ breakdown.Keywords.SynonymMatched)
          Dropped = dropped_keywords parcours input system
          Missing = breakdown.Keywords.Missing }

    let sections: AtsSections =
        { Score = breakdown.Sections.Score
          Present = breakdown.Sections.Present
          Missing = breakdown.Sections.Missing }

    { System = system
      Score = result.OverallScore
      Passes = result.PassesFilter
      Formatting =
        assessment
            (global.Ats.Text.jsRound breakdown.Formatting.Score)
            (breakdown.Formatting.Issues @ breakdown.Formatting.Details)
      Keywords = keywords
      Sections = sections
      Experience = assessment breakdown.Experience.Score breakdown.Experience.Highlights
      Education = assessment breakdown.Education.Score breakdown.Education.Notes
      Suggestions = suggestions }

/// The six systems in the panel's order. A name it does not know is left out; None when nothing is left.
let internal to_report (parcours: Resume) (input: ScoringInput) (run: RunResult) : AtsReport option =
    let found =
        [ for system in systems do
              match run.Results |> List.tryFind (fun result -> result.System = AtsSystemId.name system) with
              | Some result -> yield system, result
              | None -> () ]

    let suggestions = suggestions_by_tab (List.map fst found) run.Results

    let results =
        [ for system, result in found -> to_result parcours input (suggestions system) system result ]

    if results.IsEmpty then None
    else
        Some
            { Systems = results
              Sample = false
              ByRules = run.Answered.IsByRules }

/// The model's scores, or the rules' when the model cannot be had.
let live (deps: Deps) (settings: LlmSettings) : AtsScanner =
    fun input on_event ct ->
        task {
            let scoring = scoring_input input.Job input.Tailored
            let! run = global.Ats.Pipeline.score { deps with OnEvent = on_event } settings ct scoring
            return to_report input.Parcours scoring run
        }

let private matched_keywords =
    [ "C/C++"; "C#"; "JavaScript"; "TypeScript"; "React"; "Node.js"; "Microsoft Azure"
      "Google Cloud Platform"; "PostgreSQL"; "Blazor"; "Jenkins"; "Docker" ]

let private missing_keywords =
    [ "Software Development Life Cycle (SDLC)"; "Agile"; "RESTful APIs" ]

let private canned_system
        (system: AtsSystemId)
        (score: int)
        (formatting: int, keywords: int, sections: int, experience: int, education: int)
        (matched: int, missing: int)
        : AtsSystemResult =
    let assessment (score: int) (note: string) : AtsAssessment = { Score = score; Notes = [ note ] }
    { System = system
      Score = score
      Passes = score >= 70
      Formatting = assessment formatting "Sample formatting note."
      Keywords =
        { Score = keywords
          Matched = List.truncate matched matched_keywords
          Dropped = [ "CI/CD" ]
          Missing = List.truncate missing missing_keywords }
      Sections =
        { Score = sections
          Present = [ "Skills"; "Education"; "Work Experience"; "Projects" ]
          Missing = [ "Certifications" ] }
      Experience = assessment experience "Sample experience note."
      Education = assessment education "Sample education note."
      Suggestions = [] }

/// Workday is the one system with worked-out notes, so the panel has something real-looking to show.
let private workday : AtsSystemResult =
    let result = canned_system Workday 72 (75, 70, 80, 70, 95) (12, 3)
    let with_note (note: string) (assessment: AtsAssessment) : AtsAssessment =
        { assessment with Notes = [ note ] }
    { result with
        Formatting =
            result.Formatting
            |> with_note "Skills listed in a categorized skills section rather than embedded directly into experience bullets will be missed by Workday's proprietary text parser."
        Experience =
            result.Experience
            |> with_note "Experience entries with their dates and bullets are parsed accurately."
        Education =
            result.Education
            |> with_note "Education with its dates and GPA is parsed accurately."
        Suggestions =
            [ "Bullets without a number are the most common gap in this section. Add a metric where you have one."
              "Start each bullet with a strong action verb and state the result it had."
              "Workday's HiredScore AI engine rewards contextual operational volume and scale within experience descriptions."
              "Unquantified bullets in your most recent role are the first place to add detail." ] }

let private canned_report : AtsReport =
    { Systems =
        [ workday
          canned_system Taleo 54 (60, 45, 65, 55, 80) (5, 3)
          canned_system Icims 78 (85, 82, 85, 75, 90) (7, 1)
          canned_system Greenhouse 84 (95, 85, 90, 75, 90) (7, 1)
          canned_system Lever 80 (90, 80, 85, 75, 90) (7, 1)
          canned_system SuccessFactors 76 (85, 78, 85, 75, 90) (8, 1) ]
      Sample = true
      ByRules = false }

/// The same figures whatever it is given.
let canned : AtsScanner =
    fun _ _ _ -> Task.FromResult(Some canned_report)
