module Chameleon.Server.Pdf.Cover

open System

open Chameleon.Common.Types
open Chameleon.Server.Pdf.Compile
open Chameleon.Server.Pdf.Dir
open Chameleon.Server.Pdf.Escape

/// Plain concatenation, not `sprintf`: the template's `%` comments would need doubling.
let private preamble (contact: Contact) =
    """
\documentclass[11pt, letterpaper]{article}

% Only packages from TeX Live's base LaTeX collection (scheme-basic / BasicTeX):
\usepackage[margin=1.8cm]{geometry}
\usepackage{color}
\usepackage[colorlinks=true, urlcolor=black, pdftitle={Cover Letter}, pdfauthor={"""
    + escape contact.Name
    + """}]{hyperref}
\input{glyphtounicode}
\pdfgentounicode=1

\definecolor{muted}{gray}{0.45}

\pagestyle{empty}
\setlength{\parindent}{0pt}
\setlength{\parskip}{0.5cm}
"""

let private sender_block (contact: Contact) =
    let lines =
        [ yield sprintf "\\textbf{%s}" (escape contact.Name)
          match contact.Location with
          | Some location -> yield sprintf "{\\color{muted}\\itshape %s}" (escape location)
          | None -> ()
          yield href ("mailto:" + contact.Email) contact.Email
          match contact.Phone with
          | Some phone -> yield href ("tel:+" + phone) phone
          | None -> ()
          for link in contact.Links do
              yield href link link ]
    "\\begin{flushright}\n"
    + "    \\setlength{\\parskip}{0pt}\n"
    + (lines |> List.map (fun line -> "    " + line) |> String.concat "\\\\\n")
    + "\n\\end{flushright}\n\n"

let private first_name (contact: Contact) =
    contact.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries)
    |> Array.tryHead
    |> Option.defaultValue contact.Name

let private render_tex (contact: Contact) (letter: CoverLetter) =
    let body_tex =
        letter.Paragraphs
        |> List.map (fun p -> escape (p.Trim()))
        |> List.filter (fun p -> p <> "")
        |> List.map (fun p -> p + "\n")
        |> String.concat "\n"
    preamble contact
    + "\n\\begin{document}\n\n"
    + sender_block contact
    + "\\vspace{0.3cm}\n\n"
    + "\\textbf{Hiring Team}\\\\\n"
    + sprintf "\\textit{%s}\n\n" (escape letter.Company)
    + "\\hfill \\today\n\n"
    + escape letter.Salutation + "\n\n"
    + body_tex
    + "\n"
    + escape (first_name contact) + "\n\n"
    + "\\end{document}\n"

let public generate_cover_letter
        (tex_bin: string)
        (on_log: PdfLog -> unit)
        (dir: LatexGenDir)
        (contact: Contact)
        (letter: CoverLetter)
        : string =
    compile tex_bin on_log dir "cover" dir.CoverPath (render_tex contact letter)

/// Pipeline entry point. The run's config wins: a letter left in the docs is not compiled when the config says Skip.
let public generate_cover_letter_for
        (config: TailorConfig)
        (tex_bin: string)
        (on_log: PdfLog -> unit)
        (dir: LatexGenDir)
        (contact: Contact)
        (letter: CoverLetter option)
        : string option =
    match config.Cover, letter with
    | Write _, Some letter -> Some (generate_cover_letter tex_bin on_log dir contact letter)
    | Write _, None
    | Skip, _ -> None
