/// The review of one tailor run: what went into it, how its resume and cover letter hold up.
[<RequireQualifiedAccess>]
module Chameleon.Server.Views.Review

open System
open System.Globalization
open Giraffe.ViewEngine

open Chameleon.Common
open Chameleon.Common.Types
open Chameleon.Server.Ai
open Chameleon.Server.Components
open Chameleon.Server.Views.Layout

let private criterion_row (criterion: Evaluate.Criterion) : XmlNode =
    tr [ _class "border-b last:border-0" ] [
        td [ _class "py-2 pr-4 align-top font-medium whitespace-nowrap" ] [ encodedText criterion.Name ]
        td [ _class "py-2 pr-4 align-top tabular-nums whitespace-nowrap" ] [ encodedText $"{criterion.Score} / 5" ]
        td [ _class "py-2 align-top text-muted-foreground" ] [
            p [] [ encodedText criterion.Reason ]
            if not (String.IsNullOrWhiteSpace criterion.Quote) && criterion.Quote <> "none" then
                p [ _class "mt-1 border-l pl-2 text-xs italic" ] [ encodedText criterion.Quote ]
        ]
    ]

/// The letter review's fragment: the score and the table of criteria.
let internal report (report: Evaluate.Report) : XmlNode =
    div [ _class "flex flex-col gap-4" ] [
        div [ _class "flex items-baseline gap-2" ] [
            span [ _class "text-3xl font-semibold tabular-nums" ] [
                encodedText (report.Overall.ToString("0.0", CultureInfo.InvariantCulture))
            ]
            span [ _class "text-sm text-muted-foreground" ] [ encodedText "out of 5" ]
            if report.Sample then
                span [ _class "ml-auto rounded-md bg-muted px-2 py-0.5 text-xs text-muted-foreground" ] [
                    encodedText "Sample data"
                ]
        ]
        if report.Capped then
            p [ _class "text-sm text-muted-foreground" ] [
                encodedText "Held at 2.5: too many stock phrases or unsupported claims."
            ]
        table [ _class "w-full text-left text-sm" ] [
            thead [] [
                tr [ _class "border-b text-xs text-muted-foreground" ] [
                    th [ _class "py-2 pr-4 font-medium" ] [ encodedText "Criterion" ]
                    th [ _class "py-2 pr-4 font-medium" ] [ encodedText "Score" ]
                    th [ _class "py-2 font-medium" ] [ encodedText "Reason" ]
                ]
            ]
            tbody [] (report.Criteria |> List.map criterion_row)
        ]
    ]

/// Shown where the report would be when there is none to show.
let internal notice (message: string) : XmlNode =
    p [ _class "text-center text-sm text-muted-foreground" ] [ encodedText message ]

/// The ATS panel's island, which draws the report.
let internal ats_panel (report: AtsReport) : XmlNode =
    if List.isEmpty report.Systems then notice "The ATS scan returned nothing."
    else mount "" (AtsPanel report)

/// The AI detector panel's island.
let internal detector_panel (report: DetectorReport) : XmlNode =
    mount "" (DetectorPanel report)

/// The run's letter, when it asked for one and has one.
let internal letter_of (run: TailorRun) : CoverLetter option =
    match run.Config.Cover, run.Docs |> Option.bind _.Cover with
    | Write _, Some cover -> Some cover.Letter
    | _ -> None

let private page_section (title: string) (content: XmlNode list) : XmlNode =
    section [ _class "flex flex-col gap-3 border-t py-6 first:border-t-0 first:pt-2" ] [
        h2 [ _class "text-base font-semibold" ] [ encodedText title ]
        yield! content
    ]

/// Asks for its contents as soon as the page is up. The swap goes inside it, so the client finds the island there.
let private lazy_panel (url: string) : XmlNode =
    div [ attr "hx-get" url
          attr "hx-trigger" "load"
          attr "hx-swap" "innerHTML" ] [ notice "Loading…" ]

let private sources (profile_name: string) (run: TailorRun) (job_line: string) : XmlNode =
    let letter = letter_of run
    let on_off (value: bool) = if value then "On" else "Off"
    let rows =
        [ yield "Job posting",
                (match letter with
                 | Some letter -> $"{letter.Company}, {job_line}"
                 | None -> job_line)
          yield "CV", $"{profile_name}, latest version"
          yield "Model",
                Model.id run.Config.Model
                + (if run.Config.Mode = Real then " · live AI on" else " · live AI off")
          match letter, run.Config.Cover with
          | Some _, Write spec ->
              yield "Letter length", $"{CoverSpec.target_words spec} words"
              yield "Humanizer",
                    (match run.Config.Humanizer with
                     | Light -> "Light"
                     | Medium -> "Medium"
                     | Strong -> "Strong")
              yield "LLM touchup", on_off run.Config.LlmTouchup
          | _ -> () ]
    dl [ _class "grid grid-cols-[10rem_1fr] gap-x-4 gap-y-2 text-sm" ] [
        for label, value in rows do
            dt [ _class "text-muted-foreground" ] [ encodedText label ]
            dd [] [ encodedText value ]
    ]

let public page (auth: AuthInfo option) (profile_name: string) (run: TailorRun) (job_line: string) (show_detector: bool) : XmlNode =
    documents_layout auth profile_name run.Id [
        div [ _class "flex flex-wrap items-center gap-3 border-b px-4 py-2 text-sm text-muted-foreground" ] [
            span [] [ encodedText "Review" ]
            span [ _class "min-w-0 truncate text-foreground" ] [ encodedText job_line ]
            div [ _class "ml-auto flex items-center gap-2" ] [
                a [ _href $"/tailor/{run.Id}/documents"
                    _class (Button.classes Button.Outline Button.Size.Sm) ] [ encodedText "Back" ]
            ]
        ]
        div [ _class "min-h-0 flex-1 overflow-auto p-4" ] [
            div [ _class "mx-auto flex w-full max-w-5xl flex-col" ] [
                page_section "Sources used" [ sources profile_name run job_line ]
                page_section "ATS resume check" [
                    p [ _class "text-xs text-muted-foreground" ] [
                        encodedText "Credit: this ATS check is based on "
                        a [ _href "https://github.com/sunnypatell/ats-screener"
                            _target "_blank"
                            attr "rel" "noopener"
                            _class "text-foreground underline" ] [ encodedText "ATS Screener" ]
                        encodedText ", an open-source project by Sunny Patel. "
                        encodedText "The scores are simulations, not the vendors' own algorithms."
                    ]
                    lazy_panel $"/tailor/{run.Id}/review/ats"
                ]
                if show_detector then
                    page_section "AI detector checks" [ lazy_panel $"/tailor/{run.Id}/review/detector" ]
                page_section "Cover letter review" [
                    p [ _class "text-xs text-muted-foreground" ] [
                        encodedText "Scored with our own internal evaluations."
                    ]
                    div [ _class "mx-auto w-full max-w-3xl" ] [
                        if (letter_of run).IsSome then lazy_panel $"/tailor/{run.Id}/review/letter"
                        else notice "This run has no cover letter to review."
                    ]
                ]
            ]
        ]
        script [ _type "module"; _src "/js/app.js" ] []
    ]
