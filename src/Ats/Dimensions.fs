/// The four things scored the same way for every system: formatting, sections, experience and education
/// (`engine/scorer/{format,section,experience,education}-scorer.ts`).
module Ats.Dimensions

open System
open System.Globalization
open System.Text.RegularExpressions
open Ats.Types
open Ats.Text

let private anyCase = RegexOptions.IgnoreCase ||| RegexOptions.CultureInvariant

// ---------------------------------------------------------------------------------------------
// Formatting
// ---------------------------------------------------------------------------------------------

let private special = Regex($"""[^A-Za-z0-9_{jsSpace}.,;:!?@#$%%&*()\-+=/\\'"]""")
let private bulletStart = Regex($"^[{jsSpace}]*([-•*·▪►➤○●])[{jsSpace}]")
let private capital = Regex("[A-Z]")
// characters JavaScript's `toUpperCase` turns into two, so a line holding one is never "all caps"
let private expandsInUpperCase = Regex(@"[\u00DF\u0149\uFB00-\uFB17]")

let private allCaps (line: string) : bool =
    (jsTrim line).Length > 30
    && line = line.ToUpperInvariant()
    && not (expandsInUpperCase.IsMatch line)
    && capital.IsMatch line

/// 100 less the deductions, each scaled by how strict the system's parser is. Not rounded.
let formatting (input: ScoringInput) (strictness: float) : FormattingResult =
    let issues = ResizeArray<string>()
    let details = ResizeArray<string>()
    let mutable deductions = 0.0

    let deduct (points: float) (issue: string) (detail: string) =
        let penalty = points * strictness
        deductions <- deductions + penalty
        issues.Add issue
        details.Add $"{detail} (-{jsRound penalty})"

    if input.HasMultipleColumns then
        deduct 15.0 "multi-column layout detected"
            "multi-column layouts confuse most ATS parsers. text may be read out of order."

    if input.HasTables then
        deduct 12.0 "tables detected in resume"
            "tables are poorly supported by many ATS systems. content inside tables may be skipped entirely."

    if input.HasImages then
        deduct 8.0 "images or graphics detected"
            "ATS systems cannot read text embedded in images. logos, icons, and headshots add no value."

    if input.PageCount > 2 then
        deduct 5.0 $"resume is {input.PageCount} pages"
            "most ATS systems and recruiters prefer 1-2 pages. longer resumes may be truncated."

    if input.WordCount < 150 then
        deduct 10.0 "resume appears very short"
            $"only {input.WordCount} words detected. this may indicate parsing issues or insufficient content."
    elif input.WordCount > 1500 then
        deduct 3.0 "resume is quite long"
            $"{input.WordCount} words is above average. consider trimming to the most relevant content."

    let text = input.ResumeText

    // empty text makes this 0/0, which compares false as it does in JavaScript
    if float (special.Matches text).Count / float text.Length > 0.05 then
        deduct 8.0 "unusual characters detected"
            "high density of special characters suggests formatting issues or encoding problems."

    let lines = text.Split('\n')
    let capsLines = lines |> Array.filter allCaps |> Array.length

    if capsLines > 3 then
        deduct 3.0 "excessive use of all-caps text"
            $"{capsLines} lines are fully uppercase. this can cause parsing confusion."

    let styles =
        [ for line in lines do
            let marker = bulletStart.Match line
            if marker.Success then yield marker.Groups[1].Value ]
        |> List.distinct
        |> List.length

    if styles > 2 then
        deduct 2.0 "inconsistent bullet point styles"
            $"{styles} different bullet styles detected. use a consistent format."

    if not (input.HasMultipleColumns || input.HasTables || input.HasImages) then
        details.Add "clean single-column layout detected (good)"
    if input.PageCount <= 2 then
        details.Add "appropriate page length (good)"
    if input.WordCount >= 300 && input.WordCount <= 800 then
        details.Add "word count is in the ideal range (good)"

    { Score = max 0.0 (min 100.0 (100.0 - deductions))
      Issues = List.ofSeq issues
      Details = List.ofSeq details }

// ---------------------------------------------------------------------------------------------
// Sections
// ---------------------------------------------------------------------------------------------

/// The share of the required sections that are there.
let sections (present: string list) (required: string list) : SectionResult =
    let there = present |> List.map jsLower |> set
    let found, missing = required |> List.partition (fun section -> there.Contains(jsLower section))
    let score =
        if required.IsEmpty then 100
        else jsRound (float found.Length / float required.Length * 100.0)
    { Score = score; Present = found; Missing = missing }

// ---------------------------------------------------------------------------------------------
// Experience
// ---------------------------------------------------------------------------------------------

// `re-engineered` can never match, since a first word is stripped to letters; the source has it too
let private actionVerbs : Set<string> =
    set
        ("achieved accelerated administered advanced analyzed architected automated built centralized championed \
          collaborated conceptualized consolidated contributed converted coordinated created decreased delivered \
          designed developed directed drove eliminated enabled engineered established exceeded executed expanded \
          facilitated founded generated grew headed identified implemented improved increased influenced initiated \
          innovated integrated introduced launched led leveraged managed maximized mentored migrated modernized \
          negotiated operated optimized orchestrated organized outperformed overhauled oversaw pioneered planned \
          presented prioritized produced programmed proposed published raised recommended redesigned reduced \
          refactored reformed re-engineered reorganized replaced researched resolved restructured revamped \
          revolutionized scaled secured simplified spearheaded standardized streamlined strengthened supervised \
          surpassed synchronized trained transformed translated unified upgraded"
            .Split(' ', StringSplitOptions.RemoveEmptyEntries))

let private quantifications : Regex list =
    let gap = $"[{jsSpace}]*"
    [ Regex("[0-9]+%")
      Regex(@"\$[0-9,]+")
      Regex($"[0-9]+{gap}(?:x|times)", anyCase)
      Regex($@"[0-9]+\+?{gap}(?:users?|customers?|clients?|employees?|members?|team)", anyCase)
      Regex($@"[0-9]+\+?{gap}(?:projects?|products?|applications?|systems?|services?)", anyCase)
      Regex($"(?:top|first|#){gap}[0-9]+", anyCase)
      Regex($"[0-9]+{gap}(?:hours?|days?|weeks?|months?|years?)", anyCase)
      Regex("[0-9]{1,3}(?:,[0-9]{3})+")
      Regex($"[0-9]+{gap}(?:million|billion|thousand|k|m|b){wordEnd}", anyCase) ]

let private spaces = Regex($"[{jsSpace}]+")
let private notLetter = Regex("[^a-z]")

let private opensWithActionVerb (bullet: string) : bool =
    let first = (spaces.Split(jsTrim bullet)).[0]
    actionVerbs.Contains(notLetter.Replace(jsLower first, ""))

/// Quantified bullets up to 40 points, action verbs up to 30, and 10 to 30 for how many bullets there are.
let experience (bullets: string list) : ExperienceResult =
    if bullets.IsEmpty then
        { Score = 0
          QuantifiedBullets = 0
          TotalBullets = 0
          ActionVerbCount = 0
          Highlights = [ "no experience bullets found" ] }
    else
        let total = bullets.Length
        let quantified =
            bullets
            |> List.filter (fun bullet -> quantifications |> List.exists (fun pattern -> pattern.IsMatch bullet))
            |> List.length
        let verbs = bullets |> List.filter opensWithActionVerb |> List.length

        let quantifiedRatio = float quantified / float total
        let verbRatio = float verbs / float total
        let percent (ratio: float) = jsRound (ratio * 100.0)

        let highlights =
            [ if quantifiedRatio >= 0.4 then
                  $"{percent quantifiedRatio}%% of bullets are quantified (excellent)"
              elif quantifiedRatio >= 0.2 then
                  $"{percent quantifiedRatio}%% of bullets are quantified (good, aim for 40%%+)"
              else
                  $"only {percent quantifiedRatio}%% of bullets are quantified (add numbers, percentages, dollar amounts)"
              if verbRatio >= 0.7 then "strong use of action verbs"
              else $"{percent verbRatio}%% bullets start with action verbs (aim for 70%%+)"
              if total < 5 then $"only {total} experience bullets. consider adding more detail." ]

        let fromQuantified = min 1.0 (quantifiedRatio / 0.4) * 40.0
        let fromVerbs = min 1.0 (verbRatio / 0.7) * 30.0
        let fromCount =
            if total >= 8 then 30.0
            elif total >= 5 then 25.0
            elif total >= 3 then 20.0
            else 10.0

        { Score = jsRound (min 100.0 (fromQuantified + fromVerbs + fromCount))
          QuantifiedBullets = quantified
          TotalBullets = total
          ActionVerbCount = verbs
          Highlights = highlights }

// ---------------------------------------------------------------------------------------------
// Education
// ---------------------------------------------------------------------------------------------

// in this order: the first name found with a strictly higher level wins
let private degreeLevels : (string * int) list =
    [ "phd", 5; "ph.d", 5; "doctor", 5; "doctorate", 5
      "master", 4; "master's", 4; "mba", 4; "ms", 4; "m.s", 4; "ma", 4; "m.a", 4; "m.b.a", 4
      "bachelor", 3; "bachelor's", 3; "bs", 3; "b.s", 3; "ba", 3; "b.a", 3; "b.eng", 3
      "associate", 2; "associate's", 2; "as", 2; "a.s", 2; "aa", 2; "a.a", 2
      "diploma", 1; "certificate", 1; "certification", 1 ]

let private institution = Regex($"[A-Z][a-zA-Z]+(?:[{jsSpace}]+[A-Z][a-zA-Z]+)+")
let private year = Regex($"{wordStart}(19|20)[0-9]{{2}}{wordEnd}")
let private inOrOf = Regex($"{wordStart}(?:in|of)[{jsSpace}]+[A-Z]")
let private subjects =
    Regex(
        "(?:computer science|engineering|business|mathematics|biology|chemistry|physics|psychology|economics|finance|accounting|marketing|nursing|law|education|design)",
        anyCase
    )
let private gpaLabel = Regex($"{wordStart}gpa{wordEnd}", anyCase)
let private outOfFour = Regex($@"{wordStart}[34]\.[0-9]{{1,2}}[{jsSpace}]*/?[{jsSpace}]*4", anyCase)
let private decimalNumber = Regex(@"[0-9]\.[0-9]{1,2}")
let private honours =
    Regex(
        $@"{wordStart}(cum laude|magna cum laude|summa cum laude|dean'?s?[{jsSpace}]*list|honors?|distinction){wordEnd}",
        anyCase
    )

/// Degree 30, institution 20, year 15, field 15, GPA 10, honours 10, at most 100. No text at all gives 20.
let education (text: string) : EducationResult =
    if jsTrim text = "" then
        { Score = 20
          Notes = [ "no education section found. most positions require at least a degree listing." ] }
    else
        let lower = jsLower text
        let degree, level =
            degreeLevels
            |> List.fold
                (fun (best, highest) (name, level) ->
                    if lower.Contains name && level > highest then name, level else best, highest)
                ("", 0)

        let notes = ResizeArray<string>()
        let mutable score = 0

        if level > 0 then
            score <- score + 30
            notes.Add $"degree detected: {degree}"
        else
            notes.Add "no clear degree type found. ensure your degree is explicitly stated."

        if institution.IsMatch text then score <- score + 20
        else notes.Add "institution name may not be clearly parseable"

        if year.IsMatch text then score <- score + 15
        else notes.Add "no graduation date found. include your graduation year."

        if inOrOf.IsMatch text || subjects.IsMatch text then
            score <- score + 15
            notes.Add "field of study detected"
        else
            notes.Add "consider explicitly stating your field of study"

        if gpaLabel.IsMatch text || outOfFour.IsMatch text then
            score <- score + 10
            notes.Add "GPA listed"
            let found = decimalNumber.Match text
            if found.Success then
                let gpa = Double.Parse(found.Value, CultureInfo.InvariantCulture)
                let shown = gpa.ToString(CultureInfo.InvariantCulture)
                if gpa >= 3.5 then notes.Add $"strong GPA ({shown})"
                elif gpa < 3.0 then notes.Add "consider removing GPA below 3.0 unless required"

        if honours.IsMatch text then
            score <- score + 10
            notes.Add "academic honors detected"

        { Score = min 100 score; Notes = List.ofSeq notes }
