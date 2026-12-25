/// Sample data from `src/Chameleon.Server/samples`
/// (see the project file). Feeds the in-memory repo, the form's prefill and the canned blank-job fallback.
module Chameleon.Server.Core.Samples

open System
open System.IO
open System.Reflection
open System.Text
open System.Text.RegularExpressions

open Chameleon.Common.Types

/// The embedded file as it is on disk: nothing trimmed, line endings kept.
let private read_resource (resource: string) : string =
    use stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource)
    if isNull stream then
        failwith $"Missing embedded sample '{resource}'; check the EmbeddedResource items in Chameleon.Server.fsproj"
    use reader = new StreamReader(stream, Encoding.UTF8, true)
    reader.ReadToEnd()

let private read (name: string) : string =
    (read_resource ("samples/" + name)).TrimStart('﻿').Replace("\r\n", "\n").Trim()

let private bullet_marker = Regex(@"^(•|-)\s*")
let private tag_prefix = Regex(@"^(\[[^\]]+\]\s*)+")
let private dates_at_end = Regex(@"^(?<head>.+?)\s+(?<start>[A-Za-z]+\s+\d{4}|\d{4})\s+[–-]\s+(?<end>.+)$")
let private date_range = Regex(@"^(?<start>[A-Za-z]+\s+\d{4}|\d{4})\s+[–-]\s+(?<end>.+)$")

/// Parses `parcours.txt`, the plain-text resume, into a `Resume`. Sections, in order: `Skills` and `Technologies`
/// (`Label: a, b` lines), `Education`, `Work Experience`, and `# Projects`. Under Education and Work Experience a
/// bullet starts with "•". Under Projects it starts with "-" and may carry tags such as "[backend]", which are dropped.
/// A malformed line fails here, at startup, rather than producing an empty section.
let private parse_parcours (text: string) : Resume =
    let skills = ResizeArray<SkillGroup>()
    let education = ResizeArray<Education>()
    let experience = ResizeArray<Experience>()
    let projects = ResizeArray<Project>()

    let strip_bullet (line: string) = bullet_marker.Replace(line, "").Trim()
    let fail (line: string) : 'a = failwith $"parcours.txt: cannot read the line: {line}"
    let dates_of (value: string) : DateRange =
        let m = date_range.Match(value.Trim())
        if not m.Success then fail value
        { Start = m.Groups["start"].Value; End = m.Groups["end"].Value.Trim() }

    let mutable section = ""
    for raw in text.Replace("\r\n", "\n").Split('\n') do
        let line = raw.Trim()
        match line with
        | "" -> ()
        | "Skills" | "Technologies" -> section <- "skills"
        | "Education" -> section <- "education"
        | "Work Experience" -> section <- "experience"
        | "# Projects" -> section <- "projects"
        | _ ->
            // a "## " heading starts the projects, with or without the "# Projects" line above them
            if line.StartsWith "## " then section <- "projects"
            match section with
            | "skills" ->
                let colon = line.IndexOf ':'
                if colon < 0 then fail line
                let items = line.Substring(colon + 1).Split(',') |> Array.map (fun s -> s.Trim()) |> Array.toList
                skills.Add { Label = line.Substring(0, colon).Trim(); Items = items }
            | "education" ->
                if line.StartsWith "•" then
                    if education.Count = 0 then fail line
                    let last = education.[education.Count - 1]
                    let note = strip_bullet line
                    if note.StartsWith "GPA:" then
                        education.[education.Count - 1] <- { last with Gpa = Some (note.Substring(4).Trim()) }
                    else
                        education.[education.Count - 1] <- { last with Notes = last.Notes @ [ note ] }
                else
                    let m = dates_at_end.Match line
                    if not m.Success then fail line
                    let parts = m.Groups["head"].Value.Split([| ", " |], 2, StringSplitOptions.None)
                    let dates = { Start = m.Groups["start"].Value; End = m.Groups["end"].Value.Trim() }
                    education.Add
                        { School = parts[0]
                          Degree = (if parts.Length > 1 then parts[1] else "")
                          Dates = dates
                          Gpa = None
                          Notes = [] }
            | "experience" ->
                if line.StartsWith "•" then
                    if experience.Count = 0 then fail line
                    let last = experience.[experience.Count - 1]
                    experience.[experience.Count - 1] <- { last with Bullets = last.Bullets @ [ strip_bullet line ] }
                else
                    let m = dates_at_end.Match line
                    if not m.Success then fail line
                    // "Role, Org, Location, Arrangement": role and org first, the arrangement last, location between
                    let parts = m.Groups["head"].Value.Split(", ") |> Array.map (fun s -> s.Trim())
                    if parts.Length < 2 then fail line
                    let rest = parts.[2..]
                    let location, arrangement =
                        match rest with
                        | [||] -> None, None
                        | [| only |] -> None, Some only
                        | _ -> Some (String.Join(", ", rest.[.. rest.Length - 2])), Some rest.[rest.Length - 1]
                    experience.Add
                        { Role = parts[0]
                          Org = parts[1]
                          Location = location
                          Arrangement = arrangement
                          Dates = { Start = m.Groups["start"].Value; End = m.Groups["end"].Value.Trim() }
                          Bullets = [] }
            | "projects" ->
                if line.StartsWith "## " then
                    projects.Add
                        { Name = line.Substring(3).Trim()
                          Url = None
                          Stack = []
                          Dates = { Start = ""; End = "" }
                          Bullets = [] }
                else
                    if projects.Count = 0 then fail line
                    let last = projects.[projects.Count - 1]
                    let value (label: string) = line.Substring(label.Length).Trim()
                    if line.StartsWith "**Dates:**" then
                        projects.[projects.Count - 1] <- { last with Dates = dates_of (value "**Dates:**") }
                    elif line.StartsWith "**Link:**" then
                        let url = value "**Link:**"
                        projects.[projects.Count - 1] <- { last with Url = (if url = "" then None else Some url) }
                    elif line.StartsWith "**Technologies:**" then
                        let stack = value "**Technologies:**" |> fun s -> s.Split(',') |> Array.map (fun t -> t.Trim()) |> Array.toList
                        projects.[projects.Count - 1] <- { last with Stack = stack }
                    elif line.StartsWith "**APIs" then ()
                    elif line.StartsWith "- " then
                        let bullet = tag_prefix.Replace(strip_bullet line, "")
                        projects.[projects.Count - 1] <- { last with Bullets = last.Bullets @ [ bullet ] }
                    else fail line
            | _ -> () // text before the first section header

    { Skills = List.ofSeq skills
      Education = List.ofSeq education
      Experience = List.ofSeq experience
      Projects = List.ofSeq projects }

/// `job_desc.txt`: the sample job posting.
let job : string = read "job_desc.txt"

/// `parcours.txt`: the raw resume text. The live TailorCv step sends it to the model.
let parcours_text : string = read "parcours.txt"

/// The resume the documents and the ATS scan use: `parcours.txt`, parsed. `parcours.json` was removed from the public tree.
let resume : Resume = parse_parcours parcours_text

/// The TailorCv system prompt. Left empty in the public tree.
let tailor_prompt : string = ""
