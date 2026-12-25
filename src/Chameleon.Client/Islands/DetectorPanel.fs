namespace Chameleon.Client

open Elmish
open Elmish.React
open Feliz

/// The review page's AI detector: the overall figures, the letter with flagged sentences, and the picked sentence.
[<RequireQualifiedAccess>]
module DetectorPanel =
    open Chameleon.Common.Types

    type Model =
        { Report: DetectorReport
          Selected: int }

    type Msg = Picked of int

    let private class_of (sentence: DetectorSentence) = TextClass.of_probability sentence.AiProbability

    /// Starts on the first sentence worth looking at.
    let private init (report: DetectorReport) () : Model * Cmd<Msg> =
        { Report = report
          Selected =
            report.Sentences
            |> List.tryFindIndex (fun sentence -> class_of sentence <> TextClass.Human)
            |> Option.defaultValue 0 },
        Cmd.none

    let private update (msg: Msg) (model: Model) : Model * Cmd<Msg> =
        match msg with
        | Picked index -> { model with Selected = index }, Cmd.none

    let private class_label (kind: TextClass) =
        match kind with
        | TextClass.Ai -> "AI"
        | TextClass.Mixed -> "Mixed"
        | TextClass.Human -> "Human"

    let private class_colour (kind: TextClass) =
        match kind with
        | TextClass.Ai -> "#facc15"
        | TextClass.Mixed -> "#fb923c"
        | TextClass.Human -> "#4ade80"

    // Whole class names, so Tailwind finds them.
    let private class_text (kind: TextClass) =
        match kind with
        | TextClass.Ai -> "text-yellow-400"
        | TextClass.Mixed -> "text-orange-400"
        | TextClass.Human -> "text-green-400"

    let private highlight (kind: TextClass) (picked: bool) =
        match kind, picked with
        | TextClass.Ai, false -> "bg-yellow-400/20"
        | TextClass.Ai, true -> "bg-yellow-400/60"
        | TextClass.Mixed, false -> "bg-orange-400/20"
        | TextClass.Mixed, true -> "bg-orange-400/60"
        | TextClass.Human, false -> ""
        | TextClass.Human, true -> "bg-foreground/20"

    let private percent (value: float) = $"{int (System.Math.Round(value * 100.0))}%%"

    let private donut (report: DetectorReport) =
        let slices : DonutChart.Slice list =
            [ for kind, share in
                [ TextClass.Ai, report.Probabilities.Ai
                  TextClass.Mixed, report.Probabilities.Mixed
                  TextClass.Human, report.Probabilities.Human ] ->
                { Name = class_label kind
                  Color = class_colour kind
                  Value = share } ]
        let description =
            slices
            |> List.map (fun slice -> $"{slice.Name} {percent slice.Value}")
            |> String.concat ", "
        Html.div [
            prop.className "relative size-36 shrink-0"
            prop.children [
                DonutChart.view slices description
                Html.div [
                    prop.className "absolute inset-0 flex flex-col items-center justify-center"
                    prop.children [
                        Html.b [ prop.className "text-xl tabular-nums"; prop.text (percent report.AverageAiProbability) ]
                        Html.span [ prop.className "text-[10px] uppercase tracking-wide text-muted-foreground"; prop.text "Avg. AI" ]
                    ]
                ]
            ]
        ]

    let private overall (report: DetectorReport) =
        let row (kind: TextClass) (share: float) =
            Html.div [
                prop.key (class_label kind)
                prop.className "flex items-baseline gap-3 border-b py-2"
                prop.children [
                    Html.b [ prop.className $"w-14 text-lg tabular-nums {class_text kind}"; prop.text (percent share) ]
                    Html.span [ prop.className "text-sm font-semibold"; prop.text (class_label kind) ]
                ]
            ]
        Html.div [
            prop.className "flex flex-col gap-2"
            prop.children [
                Html.div [
                    prop.className "flex items-baseline gap-2"
                    prop.children [
                        Html.span [ prop.className "text-xs uppercase tracking-wide text-muted-foreground"; prop.text "Overall" ]
                        Html.span [ prop.className $"text-base font-bold {class_text report.Predicted}"; prop.text (class_label report.Predicted) ]
                    ]
                ]
                Html.p [ prop.className "text-xs text-muted-foreground"; prop.text report.Message ]
                Html.div [
                    prop.className "flex flex-wrap items-center gap-7"
                    prop.children [
                        donut report
                        Html.div [
                            prop.className "min-w-48 flex-1"
                            prop.children [
                                row TextClass.Ai report.Probabilities.Ai
                                row TextClass.Mixed report.Probabilities.Mixed
                                row TextClass.Human report.Probabilities.Human
                                Html.div [
                                    prop.className "pt-2 text-xs text-muted-foreground"
                                    prop.text $"Fully AI: {percent report.FullyAiProbability} chance the whole text is AI-generated"
                                ]
                            ]
                        ]
                    ]
                ]
            ]
        ]

    /// The sentences as (index, sentence), grouped back into the letter's paragraphs.
    let private paragraphs (sentences: DetectorSentence list) =
        let finished, unfinished =
            sentences
            |> List.indexed
            |> List.fold
                (fun (finished, current) (index, sentence) ->
                    let current = current @ [ index, sentence ]
                    if sentence.EndsParagraph then finished @ [ current ], [] else finished, current)
                ([], [])
        if List.isEmpty unfinished then finished else finished @ [ unfinished ]

    let private letter (model: Model) (dispatch: Msg -> unit) =
        Html.div [
            prop.className "rounded-xl border bg-card px-5 py-4 font-serif text-sm leading-7"
            prop.children [
                for number, paragraph in List.indexed (paragraphs model.Report.Sentences) do
                    Html.p [
                        prop.key number
                        prop.className "mb-4 last:mb-0"
                        prop.children [
                            for index, sentence in paragraph do
                                let picked = index = model.Selected
                                Html.span [
                                    prop.key index
                                    prop.role "button"
                                    prop.tabIndex 0
                                    prop.custom ("aria-pressed", picked)
                                    prop.className $"cursor-pointer rounded px-0.5 box-decoration-clone {highlight (class_of sentence) picked}"
                                    prop.onClick (fun _ -> dispatch (Picked index))
                                    prop.onKeyDown (fun ev ->
                                        if ev.key = "Enter" || ev.key = " " then
                                            ev.preventDefault ()
                                            dispatch (Picked index))
                                    prop.text sentence.Text
                                ]
                                Html.text " "
                        ]
                    ]
            ]
        ]

    let private selected (model: Model) =
        let sentence = model.Report.Sentences[model.Selected]
        let kind = class_of sentence
        let words =
            sentence.Text.Split([| ' ' |], System.StringSplitOptions.RemoveEmptyEntries).Length
        let meta (label: string) (value: string) =
            Html.div [
                prop.key label
                prop.className "grid grid-cols-[7rem_1fr] gap-3 text-sm"
                prop.children [
                    Html.span [ prop.className "text-muted-foreground"; prop.text label ]
                    Html.span [ prop.className "tabular-nums"; prop.text value ]
                ]
            ]
        Html.div [
            prop.className "flex flex-col gap-3"
            prop.children [
                Html.div [
                    prop.className "flex items-baseline justify-between"
                    prop.children [
                        Html.h4 [ prop.className "text-xs uppercase tracking-wide text-muted-foreground"; prop.text "Selected sentence" ]
                        Html.span [ prop.className "text-xs tabular-nums text-muted-foreground"; prop.text $"{model.Selected + 1} of {model.Report.Sentences.Length}" ]
                    ]
                ]
                Html.blockquote [
                    prop.className "border-l-4 pl-3 font-serif text-sm leading-6"
                    prop.style [ style.borderColor (class_colour kind) ]
                    prop.text sentence.Text
                ]
                Html.span [
                    prop.className $"self-start rounded-full border border-current px-2.5 py-0.5 text-xs font-bold uppercase {class_text kind}"
                    prop.text (class_label kind)
                ]
                Html.div [
                    prop.className "grid grid-cols-[4.5rem_1fr_3rem] items-center gap-2.5 text-sm"
                    prop.children [
                        Html.span [ prop.text "AI" ]
                        Html.div [
                            prop.className "h-2 overflow-hidden rounded-full bg-muted"
                            prop.children [
                                Html.div [
                                    prop.className "h-full"
                                    prop.style [
                                        style.width (length.percent (sentence.AiProbability * 100.0))
                                        style.backgroundColor (class_colour TextClass.Ai)
                                    ]
                                ]
                            ]
                        ]
                        Html.span [ prop.className "text-right tabular-nums"; prop.text (percent sentence.AiProbability) ]
                    ]
                ]
                meta "Perplexity" (string sentence.Perplexity)
                meta "Words" (string words)
                meta "Characters" (string sentence.Text.Length)
            ]
        ]

    let private view (model: Model) (dispatch: Msg -> unit) : ReactElement =
        Html.div [
            prop.className "flex flex-col gap-4"
            prop.children [
                Html.div [
                    prop.className "flex items-center gap-2"
                    prop.children [
                        if model.Report.Sample then
                            Html.span [ prop.className "rounded-md bg-muted px-2 py-0.5 text-xs text-muted-foreground"; prop.text "Sample data" ]
                        else
                            Html.span [ prop.className "text-xs font-bold uppercase tracking-wide text-muted-foreground"; prop.text "Powered by GPTZero" ]
                        Html.span [ prop.className "text-xs text-muted-foreground"; prop.text "Sentence by sentence: yellow reads as AI, orange as mixed, green as human." ]
                    ]
                ]
                overall model.Report
                Html.div [
                    prop.className "grid grid-cols-1 items-start gap-5 md:grid-cols-[1.25fr_1fr]"
                    prop.children [
                        letter model dispatch
                        selected model
                    ]
                ]
            ]
        ]

    let public mount_and_run (target: string) (report: DetectorReport) : unit =
        Program.mkProgram (init report) update view
        |> IslandRuntime.run target
