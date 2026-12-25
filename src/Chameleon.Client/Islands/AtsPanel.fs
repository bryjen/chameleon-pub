namespace Chameleon.Client

open Elmish
open Elmish.React
open Feliz

/// The review page's ATS check: a radar over all the systems and the detail of the picked one.
[<RequireQualifiedAccess>]
module AtsPanel =
    open Chameleon.Common.Types

    type Model =
        { Report: AtsReport
          Selected: AtsSystemId }

    type Msg = Picked of AtsSystemId

    /// The server only mounts this for a report with at least one system.
    let private init (report: AtsReport) () : Model * Cmd<Msg> =
        { Report = report
          Selected = report.Systems.Head.System },
        Cmd.none

    let private update (msg: Msg) (model: Model) : Model * Cmd<Msg> =
        match msg with
        | Picked system -> { model with Selected = system }, Cmd.none

    /// Everything about the picked system, keywords and notes included.
    let private selected_result (model: Model) : AtsSystemResult =
        model.Report.Systems |> List.find (fun result -> result.System = model.Selected)

    let private colour (system: AtsSystemId) =
        match system with
        | Workday -> "#d8d2bf"
        | Taleo -> "#d98a7a"
        | Icims -> "#e0a85a"
        | Greenhouse -> "#7fbf7f"
        | Lever -> "#8fb3c9"
        | SuccessFactors -> "#b7a6d9"

    let private abbreviation (system: AtsSystemId) =
        match system with
        | Workday -> "W"
        | Taleo -> "T"
        | Icims -> "i"
        | Greenhouse -> "G"
        | Lever -> "L"
        | SuccessFactors -> "SF"

    let private rating_label (score: int) =
        match AtsRating.of_score score with
        | AtsRating.Excellent -> "Excellent"
        | AtsRating.Good -> "Good"
        | AtsRating.NeedsWork -> "Needs work"

    let private radar (model: Model) (dispatch: Msg -> unit) =
        let series : RadarChart.Series list =
            [ for result in model.Report.Systems ->
                { Name = AtsSystemId.name result.System
                  Color = colour result.System
                  Values = AtsSystemResult.sub_scores result |> List.map snd } ]
        let picked (name: string) =
            model.Report.Systems
            |> List.tryFind (fun result -> AtsSystemId.name result.System = name)
            |> Option.iter (fun result -> dispatch (Picked result.System))
        RadarChart.view
            (AtsSystemResult.sub_scores (selected_result model) |> List.map fst)
            series
            (AtsSystemId.name model.Selected)
            picked

    let private picker (model: Model) (dispatch: Msg -> unit) =
        Html.div [
            prop.className "flex flex-wrap gap-2"
            prop.children [
                for result in model.Report.Systems |> List.sortByDescending _.Score do
                    let picked = result.System = model.Selected
                    Html.button [
                        prop.key (AtsSystemId.name result.System)
                        prop.type'.button
                        prop.custom ("aria-pressed", picked)
                        prop.className (
                            if picked then "inline-flex cursor-pointer items-center gap-2 rounded-full border border-primary bg-muted px-3 py-1 text-xs text-foreground"
                            else "inline-flex cursor-pointer items-center gap-2 rounded-full border bg-muted px-3 py-1 text-xs text-muted-foreground"
                        )
                        prop.onClick (fun _ -> dispatch (Picked result.System))
                        prop.children [
                            Html.span [
                                prop.className "size-2 rounded-full"
                                prop.style [ style.backgroundColor (colour result.System) ]
                            ]
                            Html.span [ prop.text $"{AtsSystemId.name result.System} · {result.Score}" ]
                        ]
                    ]
            ]
        ]

    let private score_ring (score: int) =
        let around = 2.0 * System.Math.PI * 28.0
        let circle (look: string) (extra: ISvgAttribute list) =
            Svg.circle [
                svg.cx 32
                svg.cy 32
                svg.r 28
                svg.fill "none"
                svg.strokeWidth 5
                svg.className look
                yield! extra
            ]
        Html.div [
            prop.className "relative size-16 shrink-0"
            prop.children [
                Svg.svg [
                    svg.className "size-full -rotate-90"
                    svg.viewBox (0, 0, 64, 64)
                    svg.children [
                        circle "stroke-muted" []
                        circle (AtsTier.stroke score) [
                            svg.custom ("strokeLinecap", "round")
                            svg.custom ("strokeDasharray", around)
                            svg.custom ("strokeDashoffset", around * (1.0 - float score / 100.0))
                        ]
                    ]
                ]
                Html.div [
                    prop.className $"absolute inset-0 flex items-center justify-center text-lg font-bold tabular-nums {AtsTier.text score}"
                    prop.text score
                ]
            ]
        ]

    let private bar (label: string, score: int) =
        Html.div [
            prop.key label
            prop.className "grid grid-cols-[7rem_1fr_2rem] items-center gap-2.5 text-sm"
            prop.children [
                Html.span [ prop.className "text-muted-foreground"; prop.text label ]
                Html.div [
                    prop.className "h-2 overflow-hidden rounded-full bg-muted"
                    prop.children [
                        Html.div [
                            prop.className $"score-bar h-full rounded-full {AtsTier.fill score}"
                            prop.style [ style.width (length.percent score) ]
                        ]
                    ]
                ]
                Html.span [ prop.className $"text-right tabular-nums {AtsTier.text score}"; prop.text score ]
            ]
        ]

    let private detail (result: AtsSystemResult) (sample: bool) =
        Html.div [
            prop.className "flex flex-col gap-4"
            prop.children [
                Html.div [
                    prop.className "flex items-start justify-between gap-3"
                    prop.children [
                        Html.div [
                            prop.className "flex items-center gap-3"
                            prop.children [
                                Html.div [
                                    prop.className "flex size-10 shrink-0 items-center justify-center rounded-lg bg-primary font-bold text-primary-foreground"
                                    prop.text (abbreviation result.System)
                                ]
                                Html.div [
                                    prop.children [
                                        Html.h3 [ prop.className "text-lg font-bold"; prop.text (AtsSystemId.name result.System) ]
                                        Html.div [ prop.className "text-xs uppercase tracking-wide text-muted-foreground"; prop.text (AtsSystemId.vendor result.System) ]
                                    ]
                                ]
                            ]
                        ]
                        score_ring result.Score
                    ]
                ]
                Html.div [
                    prop.className "flex items-center justify-between gap-2 text-xs font-semibold uppercase tracking-wide"
                    prop.children [
                        Html.span [
                            prop.className (
                                if result.Passes then "rounded-full border px-2.5 py-1 text-green-500"
                                else "rounded-full border px-2.5 py-1 text-red-400"
                            )
                            prop.text (if result.Passes then "✓ Likely to pass" else "✕ May be filtered")
                        ]
                        Html.span [ prop.className (AtsTier.text result.Score); prop.text (rating_label result.Score) ]
                    ]
                ]
                Html.div [
                    prop.className "flex flex-col gap-2"
                    prop.children [ for row in AtsSystemResult.sub_scores result -> bar row ]
                ]
                AtsDetails.view result sample
            ]
        ]

    let private view (model: Model) (dispatch: Msg -> unit) : ReactElement =
        Html.div [
            prop.className "flex flex-col gap-3"
            prop.children [
                if model.Report.Sample then
                    Html.span [ prop.className "self-start rounded-md bg-muted px-2 py-0.5 text-xs text-muted-foreground"; prop.text "Sample data" ]
                // silent when the model answered
                if model.Report.ByRules then
                    Html.span [ prop.className "self-start rounded-md bg-muted px-2 py-0.5 text-xs text-muted-foreground"; prop.text "Scored by the backup rules: the model could not be used." ]
                Html.div [
                    prop.className "grid grid-cols-1 items-start gap-5 md:grid-cols-2"
                    prop.children [
                        Html.div [
                            prop.className "rounded-xl border bg-card p-3"
                            prop.children [ radar model dispatch ]
                        ]
                        Html.div [
                            prop.className "flex flex-col gap-4"
                            prop.children [
                                picker model dispatch
                                detail (selected_result model) model.Report.Sample
                            ]
                        ]
                    ]
                ]
            ]
        ]

    let public mount_and_run (target: string) (report: AtsReport) : unit =
        Program.mkProgram (init report) update view
        |> IslandRuntime.run target
