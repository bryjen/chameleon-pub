module Chameleon.Server.Pdf.Cv

open Chameleon.Common.Types
open Chameleon.Server.Pdf.Compile
open Chameleon.Server.Pdf.Dir
open Chameleon.Server.Pdf.Escape

/// Plain concatenation, not `sprintf`: the template's `%` comments would need doubling.
let private preamble (contact: Contact) =
    """
\documentclass[10pt, letterpaper]{article}

% Base LaTeX packages only, plus charter for the font
\usepackage[
    ignoreheadfoot,
    top=0.8cm,
    bottom=0.8cm,
    left=0.8cm,
    right=0.8cm,
    footskip=1.0cm,
]{geometry}
\usepackage[T1]{fontenc}
\usepackage{charter}

% Body text 9.5pt, small text 8.5pt (not available as class options)
\makeatletter
\renewcommand\normalsize{\@setfontsize\normalsize{9.5pt}{11pt}}
\renewcommand\small{\@setfontsize\small{8.5pt}{10.2pt}}
\makeatother

\usepackage[
    pdftitle={"""
    + escape contact.Name
    + """ - CV},
    pdfauthor={"""
    + escape contact.Name
    + """},
    colorlinks=true,
    urlcolor=black
]{hyperref}

% ATS-friendly text extraction
% (skipped automatically if the file is missing or the engine isn't pdfLaTeX)
\ifdefined\pdfgentounicode
    \IfFileExists{glyphtounicode.tex}{\input{glyphtounicode}\pdfgentounicode=1}{}
\fi

% ---- Spacing controls ----
\newlength{\sectiontopspace}      \setlength{\sectiontopspace}{0.2cm}
\newlength{\sectionbottomspace}   \setlength{\sectionbottomspace}{0cm}
\newlength{\entryspace}           \setlength{\entryspace}{0.03cm}   % title row -> bullets
\newlength{\projvspace}           \setlength{\projvspace}{0.10cm}    % between entries
\newlength{\technologiesvspace}   \setlength{\technologiesvspace}{0.03cm}
\newlength{\ftlhspace}            \setlength{\ftlhspace}{0.8cm}     % frameworks table indent
\newlength{\indenthspace}         \setlength{\indenthspace}{0.4cm}  % project name -> stack
\newlength{\datecolwidth}         \setlength{\datecolwidth}{4.5cm}  % right-hand date column
% ---------------------------

\raggedright
\pagestyle{empty}
\setcounter{secnumdepth}{0}
\setlength{\parindent}{0pt}
\setlength{\topskip}{0pt}

% Section: bold, large, rule underneath; avoids breaking right after the title
\renewcommand{\section}[1]{%
    \par\vskip 0pt plus 4\baselineskip\penalty-200\vskip 0pt plus -4\baselineskip
    \vspace{\sectiontopspace}%
    {\hspace{-1pt}\bfseries\fontsize{11.5pt}{13.5pt}\selectfont #1\par}%
    \vspace{1pt}\hrule\prevdepth=0pt\vspace{\sectionbottomspace}%
}

% Bullet lists
\renewcommand\labelitemi{$\vcenter{\hbox{\small$\bullet$}}$}
\newenvironment{highlights}{%
    \begin{list}{\labelitemi}{%
        \setlength{\topsep}{0pt}%
        \setlength{\parsep}{0.03cm}%
        \setlength{\partopsep}{0pt}%
        \setlength{\itemsep}{0pt}%
        \setlength{\leftmargin}{18pt}%
        \setlength{\labelsep}{4pt}%
        \setlength{\labelwidth}{6pt}%
    }%
}{%
    \end{list}%
}
% Bullets for work experience and projects: half a point smaller than body text
\newenvironment{entryhighlights}{%
    \fontsize{9pt}{10.5pt}\selectfont\begin{highlights}%
}{%
    \end{highlights}%
}

% Entries
\newenvironment{onecolentry}{\par}{\par}

% Single-line entry: the right-hand text is pushed to the right margin with \hfill
\newenvironment{twocolentry}[1]{%
    \def\secondColumn{#1}%
    \par\noindent\raggedright
}{%
    \hfill\secondColumn\par
}

% Header
\newenvironment{header}{%
    \setlength{\topsep}{0pt}\par\kern\topsep\centering\linespread{1.5}%
}{%
    \par\kern\topsep
}

% Separator between header links
\newsavebox\ANDbox
\sbox\ANDbox{$|$}
\newcommand{\AND}{\unskip\kern 5pt\copy\ANDbox\kern 5pt\ignorespaces}
"""

let private dates (d: DateRange) = sprintf "%s -- %s" (escape d.Start) (escape d.End)

/// `env` is `entryhighlights` for experience and projects, `highlights` for education.
let private bullets (env: string) (items: string list) =
    if items.IsEmpty then ""
    else
        let lines = items |> List.map (fun b -> "                \\item " + markup b) |> String.concat "\n"
        sprintf "            \\begin{%s}\n%s\n            \\end{%s}\n" env lines env

let private header_mbox (tex: string) = sprintf "        \\mbox{%s}" tex

let private header_line (contact: Contact) =
    let parts =
        [ Some (header_mbox (sprintf "\\href{mailto:%s}{%s}" contact.Email (escape contact.Email)))
          contact.Phone |> Option.map (fun p -> header_mbox (href ("tel:+" + p) p))
          contact.Location |> Option.map (fun location -> header_mbox (escape location)) ]
        @ (contact.Links
           |> List.map (fun link ->
               let rendered = href link link
               let labeled =
                   if link.Contains("linkedin.") || link.Contains("github.") then rendered
                   else sprintf "\\textbf{%s}" rendered
               Some (header_mbox labeled)))
        |> List.choose id
    String.concat "\n        \\AND\n" parts

/// One paragraph per group: bold label, then the items on the same line.
let private skills_section (skills: SkillGroup list) =
    skills
    |> List.mapi (fun index group ->
        let spacing =
            if index = skills.Length - 1 then ""
            else "        \\vspace{\\technologiesvspace}\n"
        sprintf
            "        \\begin{onecolentry}\n            \\textbf{%s:} %s\n        \\end{onecolentry}\n%s"
            (escape group.Label)
            (escape (String.concat ", " group.Items))
            spacing)
    |> String.concat "\n"

let private experience_block (e: Experience) =
    let left_bits =
        [ sprintf "\\textbf{%s}" (escape e.Role)
          escape e.Org ]
        @ (e.Location |> Option.map escape |> Option.toList)
        @ (e.Arrangement |> Option.map escape |> Option.toList)
    sprintf
        "        \\begin{twocolentry}{%s}\n            %s\n        \\end{twocolentry}\n        \\vspace{\\entryspace}\n        \\begin{onecolentry}\n%s        \\end{onecolentry}\n"
        (dates e.Dates)
        (String.concat ", " left_bits)
        (bullets "entryhighlights" e.Bullets)

let private education_block (e: Education) =
    let extra =
        (e.Gpa |> Option.map (fun g -> "GPA: " + g) |> Option.toList) @ e.Notes
    sprintf
        "        \\begin{twocolentry}{%s}\n            \\textbf{%s}, %s\n        \\end{twocolentry}\n        \\vspace{\\entryspace}\n        \\begin{onecolentry}\n%s        \\end{onecolentry}\n"
        (dates e.Dates)
        (escape e.School)
        (escape e.Degree)
        (bullets "highlights" extra)

let private project_block (p: Project) =
    let name =
        match p.Url with
        | Some url ->
            let target =
                if url.StartsWith("http://") || url.StartsWith("https://") then url else "https://" + url
            sprintf
                "\\href{%s}{\\textbf{%s}} \\href{%s}{\\textit{(%s)}}"
                target
                (escape p.Name)
                target
                (escape url)
        | None -> sprintf "\\textbf{%s}" (escape p.Name)
    // The stack sits on its own line under the name, as in the template.
    let stack =
        if p.Stack.IsEmpty then ""
        else "\\\\\n            {\\small\\textit{" + escape (String.concat ", " p.Stack) + "}}"
    sprintf
        "        \\begin{twocolentry}{%s}\n            %s%s\n        \\end{twocolentry}\n        \\vspace{\\entryspace}\n        \\begin{onecolentry}\n%s        \\end{onecolentry}\n"
        (dates p.Dates)
        name
        stack
        (bullets "entryhighlights" p.Bullets)

let private join_entries (blocks: string list) =
    blocks |> String.concat "        \\vspace{\\projvspace}\n\n"

/// All projects in one run; the page breaks wherever LaTeX puts it.
let private project_section (projects: Project list) =
    join_entries (projects |> List.map project_block)

let private render_tex (contact: Contact) (resume: Resume) =
    preamble contact
    + "\n\\begin{document}\n\n"
    + "    \\begin{header}\n"
    + sprintf "        \\fontsize{24.5pt}{24.5pt}\\selectfont %s\n\n" (escape contact.Name)
    + "        \\vspace{0pt}\n\n"
    + "        \\normalsize\n"
    + header_line contact + "\n"
    + "    \\end{header}\n\n"
    + "    \\vspace{\\dimexpr 5pt - \\sectiontopspace\\relax}\n\n"
    + "    \\section{Skills}\n\n"
    + skills_section resume.Skills
    + "\n    \\section{Education}\n\n"
    + (resume.Education |> List.map education_block |> String.concat "\n")
    + "\n    \\section{Work Experience}\n\n"
    + join_entries (resume.Experience |> List.map experience_block)
    + "\n    \\section{Projects}\n\n"
    + project_section resume.Projects
    + "\n\\end{document}\n"

let public generate_cv
        (tex_bin: string)
        (on_log: PdfLog -> unit)
        (dir: LatexGenDir)
        (contact: Contact)
        (resume: Resume)
        : string =
    compile tex_bin on_log dir "resume" dir.CvPath (render_tex contact resume)
