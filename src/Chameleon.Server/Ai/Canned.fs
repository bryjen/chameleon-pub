/// Fake steps: no keys, no cost. They wait, log plausible lines and return usable data,
/// so the UI and the PDF stage can be worked on without the model or the humanizer.
module Chameleon.Server.Ai.Canned

open System
open System.Text.RegularExpressions
open System.Threading.Tasks

open Chameleon.Common.Types
open Chameleon.Server.Ai.Steps
open Chameleon.Server.Core

/// A blank job description falls back to the sample posting.
let private job_or_sample (job: string) =
    if String.IsNullOrWhiteSpace job then Samples.job else job

/// True when `text` appears in the job as a whole word or phrase, so "C" does not match inside "Communication".
let private mentioned (job: string) (text: string) =
    Regex.IsMatch(job, @"(?<![\w#+/])" + Regex.Escape text + @"(?![\w#+])", RegexOptions.IgnoreCase)

/// The role and company from the posting's header: its first line is the title, and its second line starts with
/// the company before a "|" ("Lumen Labs | Montréal, QC (hybrid) | Full-time"). Falls back to plain words.
let private role_and_company (job: string) : string * string =
    let lines = job.Replace("\r\n", "\n").Split('\n') |> Array.map (fun l -> l.Trim()) |> Array.filter (fun l -> l <> "")
    let role = if lines.Length > 0 then lines.[0] else "the role"
    let company =
        match (if lines.Length > 1 then lines.[1] else "").Split('|') with
        | parts when parts.Length > 1 && parts.[0].Trim() <> "" -> parts.[0].Trim()
        | _ -> "the company"
    role, company

/// The first sentence of the posting's "About the role" paragraph: what the company does. None when there is no such section.
let private mission (job: string) : string option =
    let lines = job.Replace("\r\n", "\n").Split('\n') |> Array.map (fun l -> l.Trim())
    match Array.tryFindIndex (fun (l: string) -> l.StartsWith "About the role") lines with
    | Some i when i + 1 < lines.Length ->
        let m = Regex.Match(lines.[i + 1], @"^.+?[.!?](\s|$)")
        if m.Success then Some (m.Value.Trim()) else None
    | _ -> None

/// The bullets under a posting heading, without their "- " markers.
let private section_bullets (job: string) (heading: string) : string list =
    let lines = job.Replace("\r\n", "\n").Split('\n') |> Array.map (fun l -> l.Trim())
    match Array.tryFindIndex (fun (l: string) -> l = heading) lines with
    | Some i ->
        lines.[i + 1 ..]
        |> Array.takeWhile (fun l -> l = "" || l.StartsWith "- ")
        |> Array.filter (fun l -> l.StartsWith "- ")
        |> Array.map (fun l -> l.Substring(2).Trim())
        |> Array.toList
    | None -> []

/// A cover letter from the posting and the source resume. Built only from what the posting says and what the resume
/// lists: the company's mission, the duties the posting describes, the two most recent roles, the skills the posting
/// names, and a project. Each role's bullets form one paragraph.
let private letter_for (job: string) (resume: Resume) : CoverLetter =
    let role, company = role_and_company job
    let lower_first (text: string) = if text = "" then text else string (Char.ToLower text.[0]) + text.Substring 1
    let sentence (text: string) = if text.EndsWith "." then text else text + "."
    let sentences (bullets: string list) = bullets |> List.map sentence |> String.concat " "
    let listed (items: string list) =
        match items with
        | [] -> ""
        | [ one ] -> one
        | _ -> String.concat ", " (List.take (items.Length - 1) items) + " and " + List.last items

    let opening =
        match mission job with
        | Some m -> $"I am applying for the {role} role at {company}. {m}"
        | None -> $"I am applying for the {role} role at {company}."

    let duties =
        match section_bullets job "What you'll do" |> List.truncate 2 with
        | [] -> []
        | first :: second ->
            let rest_text = second |> List.map sentence |> String.concat " "
            [ $"What drew me to this role is the chance to {lower_first (sentence first)} {rest_text}".Trim() ]

    let experience =
        match resume.Experience with
        | [] -> []
        | first :: rest ->
            [ match first.Bullets with
              | [] -> ()
              | bullets ->
                  yield
                      $"Most recently, as a {first.Role} at {first.Org} ({first.Dates.Start} to {first.Dates.End}), I "
                      + lower_first (sentences (List.truncate 3 bullets))
              match rest with
              | second :: _ ->
                  yield $"Before that, at {second.Org}, I worked as a {second.Role} ({second.Dates.Start} to {second.Dates.End}). {sentences (List.truncate 2 second.Bullets)}"
              | [] -> () ]

    let skills =
        resume.Skills
        |> List.collect _.Items
        |> List.filter (mentioned job)
        |> List.distinct
        |> List.truncate 6
    let skills_line =
        if skills.IsEmpty then []
        else [ $"The posting names {listed skills}. I use these tools day to day." ]

    let project =
        match resume.Projects with
        | p :: _ ->
            [ $"Outside of work, I built {p.Name} ({p.Dates.Start} to {p.Dates.End}). {sentences (List.truncate 2 p.Bullets)}" ]
        | [] -> []

    let closing =
        [ $"I would welcome the chance to talk about how my background fits the {role} role. Thank you for your time and consideration." ]

    { Company = company
      Salutation = $"Dear {company} Hiring Team,"
      Paragraphs = [ opening ] @ duties @ experience @ (skills_line @ project) @ closing }

/// Plays a script: wait, move the substep if one is given, log.
let private play (ctx: StepCtx) (lines: (int * LogLevel * string * int option) list) : Task =
    task {
        for delay, level, message, substep in lines do
            do! Task.Delay(delay, ctx.Ct)
            match substep with
            | Some index -> ctx.Substep index
            | None -> ()
            ctx.Log level message
    }

let steps : TailorSteps =
    { TailorCv =
        fun ctx resume job ->
            task {
                let job = job_or_sample job
                let keywords =
                    resume.Skills
                    |> List.collect _.Items
                    |> List.filter (mentioned job)
                    |> List.truncate 8
                let keyword_line =
                    match keywords with
                    | [] -> "No resume skills named in the job description"
                    | found -> "Skills the job names: " + String.concat ", " found
                let role, company = role_and_company job
                do!
                    play ctx
                        [ 200, Info, $"Starting generation for \"{role}\" @ {company} (sample data)", Some 0
                          300, Debug, $"Job description: {Docs.words job} words", None
                          250, Debug, keyword_line, None
                          400, Info, $"Tailoring CV (canned, model {Model.id ctx.Model})", None
                          700, Debug, "Skill groups reordered by relevance", None
                          300, Info, "Checking the CV against the source resume", Some 1
                          250, Debug, "Grounding ✓ (0 issues)", None ]
                // The source resume as it is (parcours.txt), nothing rewritten.
                return resume
            }
      WriteCover =
        fun ctx spec resume job ->
            task {
                let job = job_or_sample job
                let letter = letter_for job resume
                let body = String.concat " " letter.Paragraphs
                do!
                    play ctx
                        [ 600, Info, $"Drafting cover letter (canned, target {spec.MinWords}–{spec.MaxWords} words)", Some 2
                          800, Debug, $"Cover letter draft: {Docs.words body} words, {letter.Paragraphs.Length} paragraphs", None ]
                return letter
            }
      Humanize =
        fun ctx strength _ _ paragraphs ->
            task {
                do! play ctx [ 300, Info, $"Humanizing {paragraphs.Length} paragraphs (canned, strength {strength})", Some 0 ]
                for index, paragraph in List.indexed paragraphs do
                    let n = Docs.words paragraph
                    do! play ctx [ 500, Debug, $"[{index}] ok (attempt 1, {n} -> {n} words)", None ]
                do!
                    play ctx
                        [ 300, Info, "Checking facts survived", Some 1
                          250, Info, $"{paragraphs.Length}/{paragraphs.Length} paragraphs humanized", None ]
                return paragraphs
            }
      Touchup =
        fun ctx _ _ paragraphs ->
            task {
                do!
                    play ctx
                        [ 300, Info, "Copy-editing letter (canned)", Some 0
                          400, Info, "Measuring edits", Some 1
                          200, Info, "0% of words changed", None ]
                return paragraphs
            } }
