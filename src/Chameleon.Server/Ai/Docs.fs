/// Builds the stored documents from the pipeline's data. `Text` is derived here, never written separately,
/// so the raw-text view always says what the PDF says.
module Chameleon.Server.Ai.Docs

open System

open Chameleon.Common.Types
open Chameleon.Server.Pdf

let words (text: string) =
    text.Split([| ' '; '\n'; '\r'; '\t' |], StringSplitOptions.RemoveEmptyEntries).Length

let private contact_line (contact: Contact) =
    [ yield contact.Email
      match contact.Phone with
      | Some phone -> yield phone
      | None -> ()
      match contact.Location with
      | Some location -> yield location
      | None -> ()
      yield! contact.Links ]
    |> String.concat " | "

let private first_name (contact: Contact) =
    contact.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries)
    |> Array.tryHead
    |> Option.defaultValue contact.Name

/// The resume body in the raw-text notation (`## section`, `### left | right`, `- bullet`).
/// Also the facts the touch-up checks the letter against.
let resume_text (resume: Resume) : string =
    let place (exp: Experience) =
        [ match exp.Location with
          | Some location -> yield location
          | None -> ()
          match exp.Arrangement with
          | Some arrangement -> yield arrangement
          | None -> () ]
        |> String.concat ", "
    let heading (left: string) (where: string) =
        if where = "" then left else left + ", " + where
    let project_title (project: Project) =
        let name =
            match project.Url with
            | Some url -> project.Name + " (" + url + ")"
            | None -> project.Name
        match project.Stack with
        | [] -> name
        | stack -> name + " — " + String.concat ", " stack
    [ yield "## Skills"
      for group in resume.Skills do
          yield group.Label + ": " + String.concat ", " group.Items
      yield ""
      yield "## Experience"
      for exp in resume.Experience do
          let title = heading (exp.Role + ", " + exp.Org) (place exp)
          yield $"### {title} | {exp.Dates.Start} – {exp.Dates.End}"
          for bullet in exp.Bullets do
              yield $"- {Escape.plain bullet}"
          yield ""
      yield "## Projects"
      for project in resume.Projects do
          yield $"### {project_title project} | {project.Dates.Start} – {project.Dates.End}"
          for bullet in project.Bullets do
              yield $"- {Escape.plain bullet}"
          yield ""
      yield "## Education"
      for edu in resume.Education do
          yield $"### {edu.Degree}, {edu.School} | {edu.Dates.Start} – {edu.Dates.End}"
          match edu.Gpa with
          | Some gpa -> yield $"- GPA: {gpa}"
          | None -> ()
          for note in edu.Notes do
              yield $"- {note}" ]
    |> String.concat "\n"

let cv_text (contact: Contact) (resume: Resume) : string =
    $"# {contact.Name}\n> {contact_line contact}\n\n" + resume_text resume

/// Mirrors the PDF template: sender, salutation, body, first-name sign-off.
let cover_text (contact: Contact) (letter: CoverLetter) : string =
    [ yield $"> {contact.Name}"
      yield $"> {contact_line contact}"
      yield ""
      yield letter.Salutation
      for paragraph in letter.Paragraphs do
          yield ""
          yield paragraph
      yield ""
      yield first_name contact ]
    |> String.concat "\n"

/// The letter and the earlier stages of its body, when there is a letter.
let build (contact: Contact) (cv: Resume) (letter: (CoverLetter * CoverStages) option) : TailoredDocs =
    { Cv = { Text = cv_text contact cv; Resume = cv }
      Cover =
        letter
        |> Option.map (fun (letter, stages) ->
            let at (paragraphs: string list) = cover_text contact { letter with Paragraphs = paragraphs }
            { Text = at letter.Paragraphs
              Draft = at stages.Draft
              Humanized = at stages.Humanized
              Letter = letter }) }
