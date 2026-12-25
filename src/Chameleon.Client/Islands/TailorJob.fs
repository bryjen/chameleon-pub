namespace Chameleon.Client

open Elmish
open Elmish.React
open Feliz

[<RequireQualifiedAccess>]
module TailorJob =
    open Browser.Dom
    open Browser.Types
    open Fable.Core
    open Thoth.Json.JavaScript
    open Chameleon.Common
    open Chameleon.Common.Types

    type Model =
        { Status: string
          Steps: (TailorStep * StepStatus) list
          Current: (TailorStep * int) option
          Logs: TailorLog list
          Times: StepTime list
          /// Milliseconds into the run: the latest the server reported, ticked forward while it runs.
          NowMs: int
          Stats: RunStats option
          Filter: TailorLogs.Filter
          Search: string
          Follow: bool
          JobId: System.Guid
          Config: TailorConfig
          Ready: bool
          Failed: bool }

    type Msg =
        | Got of string
        | StreamDown
        | Ticked
        | FilterPicked of TailorLogs.Filter
        | SearchTyped of string
        | FollowChanged of bool

    let private tick_ms = 200

    let private step_label (step: TailorStep) =
        match step with
        | Raw -> "Generating raw content"
        | Humanize -> "Humanizer pipeline"
        | Touchup -> "Finishing touch-ups"
        | Render -> "Building PDFs"
        | AtsScan -> "ATS check"

    let private substeps (config: TailorConfig) (step: TailorStep) =
        match step with
        | Raw ->
            [ "Tailor CV to the job"
              "Check CV against the source resume"
              if TailorConfig.writes_cover config then "Draft cover letter" ]
        | Humanize ->
            [ "Rewrite paragraphs (ZH → JA → FI → EN)"
              "Check facts survived" ]
        | Touchup ->
            [ "Copy-edit letter"
              "Measure edits" ]
        | Render ->
            [ "Compile CV"
              if TailorConfig.writes_cover config then "Compile cover letter" ]
        | AtsScan -> [ "Score the tailored CV" ]

    /// The page header is server-rendered, so step 3 is unlocked in the DOM directly.
    let private unlock_documents_step () =
        let set_hidden (slot: string) (hidden: bool) =
            match document.querySelector $"[data-slot=\"{slot}\"]" with
            | null -> ()
            | element ->
                if hidden then element.setAttribute ("hidden", "hidden")
                else element.removeAttribute "hidden"
        set_hidden "step-documents-locked" true
        set_hidden "step-documents-open" false

    let private listen (job_id: System.Guid) dispatch =
        let source = Browser.EventSource.EventSource.Create $"/tailor/{job_id}/events"
        let clock = window.setInterval ((fun _ -> dispatch Ticked), tick_ms)
        let closed = ref false
        let close () =
            closed.Value <- true
            window.clearInterval clock
            source.close ()
        source.onmessage <- fun ev ->
            let raw = string ev.data
            match Decode.fromString Codecs.tailorEventDecoder raw with
            | Ok (Completed _) ->
                unlock_documents_step ()
                close ()
            | Ok (Failed _) -> close ()
            | _ -> ()
            dispatch (Got raw)
        source.onerror <- fun _ ->
            if not closed.Value then
                window.clearInterval clock
                dispatch StreamDown

    let public init (job_id: System.Guid) (config: TailorConfig) () : Model * Cmd<Msg> =
        { Status = "Generating…"
          Steps = TailorStep.for_config config |> List.map (fun step -> step, Pending)
          Current = None
          Logs = []
          Times = []
          NowMs = 0
          Stats = None
          Filter = TailorLogs.All
          Search = ""
          Follow = true
          JobId = job_id
          Config = config
          Ready = false
          Failed = false },
        Cmd.ofEffect (listen job_id)

    let private latest_ms (times: StepTime list) (logs: TailorLog list) =
        [ 0
          for time in times do
              time.StartMs
              yield! Option.toList time.EndMs
          for entry in logs do
              entry.ElapsedMs ]
        |> List.max

    let public update (msg: Msg) (model: Model) : Model * Cmd<Msg> =
        match msg with
        | Got json ->
            match Decode.fromString Codecs.tailorEventDecoder json with
            | Ok (ClientConnected (steps, current, logs, times)) ->
                { model with
                    Status = "Generating…"
                    Steps = steps
                    Current = current
                    Logs = logs
                    Times = times
                    NowMs = latest_ms times logs
                    Ready = false
                    Failed = false },
                Cmd.none
            | Ok (StepChanged (step, status, elapsed_ms)) ->
                let steps =
                    model.Steps
                    |> List.map (fun (item, current) -> if item = step then item, status else item, current)
                let current =
                    match status with
                    | Done -> None
                    | _ -> model.Current
                { model with
                    Steps = steps
                    Current = current
                    Times = StepTime.apply model.Times step status elapsed_ms
                    NowMs = max model.NowMs elapsed_ms },
                Cmd.none
            | Ok (Substep (step, index)) ->
                { model with Current = Some (step, index) }, Cmd.none
            | Ok (Log entry) ->
                { model with Logs = model.Logs @ [ entry ]; NowMs = max model.NowMs entry.ElapsedMs }, Cmd.none
            | Ok (Completed (_, stats)) ->
                { model with Status = "Ready"; Ready = true; Failed = false; Current = None; Stats = stats }, Cmd.none
            | Ok (Failed message) ->
                { model with Status = message; Failed = true; Ready = false }, Cmd.none
            | Result.Error message ->
                { model with Status = message; Failed = true }, Cmd.none
        | StreamDown ->
            if model.Ready || model.Failed then
                model, Cmd.none
            else
                { model with Status = "The tailor stream stopped."; Failed = true }, Cmd.none
        | Ticked ->
            if model.Ready || model.Failed then
                model, Cmd.none
            else
                { model with NowMs = model.NowMs + tick_ms }, Cmd.none
        | FilterPicked filter -> { model with Filter = filter }, Cmd.none
        | SearchTyped search -> { model with Search = search }, Cmd.none
        | FollowChanged follow -> { model with Follow = follow }, Cmd.none

    let private sub_state (status: StepStatus) (current: (TailorStep * int) option) (step: TailorStep) (index: int) =
        match status with
        | Done -> "done"
        | Pending -> "pending"
        | Running ->
            match current with
            | Some (current_step, current_index) when current_step = step && index < current_index -> "done"
            | Some (current_step, current_index) when current_step = step && index = current_index -> "running"
            | _ -> "pending"

    let private seconds (ms: int) =
        (float ms / 1000.0).ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + "s"

    /// How far through its substeps a step is, from 0 to 1.
    let private step_fraction (model: Model) (step: TailorStep) (status: StepStatus) =
        match status with
        | Done -> 1.0
        | Pending -> 0.0
        | Running ->
            match model.Current with
            | Some (current_step, index) when current_step = step ->
                float index / float (substeps model.Config step).Length
            | _ -> 0.0

    let private sentence (model: Model) =
        if model.Ready then
            $"Finished in {seconds model.NowMs}. Your documents are ready."
        elif model.Failed then
            "The run stopped before finishing."
        else
            match model.Steps |> List.tryFindIndex (fun (_, status) -> status = Running) with
            | Some index ->
                let step = fst model.Steps[index]
                $"Step {index + 1} of {model.Steps.Length}: {(step_label step).ToLower()}. {seconds model.NowMs} elapsed."
            | None -> "Waiting for the next step."

    let private ring (model: Model) =
        let done_count = model.Steps |> List.filter (fun (_, status) -> status = Done) |> List.length
        let fraction = model.Steps |> List.averageBy (fun (step, status) -> step_fraction model step status)
        let around = 2.0 * System.Math.PI * 52.0
        let circle (look: string) (extra: ISvgAttribute list) =
            Svg.circle [
                svg.cx 58
                svg.cy 58
                svg.r 52
                svg.fill "none"
                svg.strokeWidth 6
                svg.className look
                yield! extra
            ]
        Html.div [
            prop.className "relative size-24 shrink-0"
            prop.children [
                Svg.svg [
                    svg.className "size-full -rotate-90"
                    svg.viewBox (0, 0, 116, 116)
                    svg.children [
                        circle "stroke-muted" []
                        circle "stroke-primary transition-all duration-500" [
                            svg.custom ("strokeLinecap", "round")
                            svg.custom ("strokeDasharray", around)
                            svg.custom ("strokeDashoffset", around * (1.0 - fraction))
                        ]
                    ]
                ]
                Html.div [
                    prop.className "absolute inset-0 flex flex-col items-center justify-center"
                    prop.children [
                        Html.span [ prop.className "text-xl font-semibold tabular-nums"; prop.text $"{done_count}/{model.Steps.Length}" ]
                        Html.span [ prop.className "text-xs text-muted-foreground"; prop.text "stages" ]
                    ]
                ]
            ]
        ]

    let private stats_row (stats: RunStats option) =
        let cell (look: string) (label: string) (value: int option) =
            Html.div [
                prop.className $"py-3 {look}"
                prop.children [
                    Html.div [
                        prop.className "text-lg font-semibold tabular-nums"
                        prop.text (value |> Option.map string |> Option.defaultValue "—")
                    ]
                    Html.div [ prop.className "text-xs text-muted-foreground"; prop.text label ]
                ]
            ]
        Html.div [
            prop.className "grid grid-cols-2 border-y"
            prop.children [
                cell "" "words" (stats |> Option.map _.Words)
                cell "border-l pl-3.5" "rewrites" (stats |> Option.map _.Rewrites)
            ]
        ]

    let private stage_row (model: Model) (step: TailorStep, status: StepStatus) =
        let time =
            model.Times
            |> List.tryFind (fun time -> time.Step = step)
            |> Option.map (fun time -> seconds (max 0 (defaultArg time.EndMs model.NowMs - time.StartMs)))
            |> Option.defaultValue "—"
        let dot =
            match status with
            | Done -> "border-primary bg-primary"
            | Running when model.Failed -> "border-destructive bg-destructive"
            | Running -> "border-amber-300 bg-amber-300 animate-pulse motion-reduce:animate-none"
            | Pending -> "border-muted-foreground"
        Html.li [
            prop.className (if status = Pending then "py-3 opacity-55 transition-opacity" else "py-3 transition-opacity")
            prop.children [
                Html.div [
                    prop.className "flex items-center gap-2.5"
                    prop.children [
                        Html.span [ prop.className $"size-2.5 shrink-0 rounded-full border {dot}" ]
                        Html.span [ prop.className "flex-1 text-sm font-medium"; prop.text (step_label step) ]
                        Html.span [ prop.className "text-xs tabular-nums text-muted-foreground"; prop.text time ]
                    ]
                ]
                Html.div [
                    prop.className "mt-2 ml-5 h-1.5 overflow-hidden rounded-full bg-muted"
                    prop.children [
                        Html.div [
                            prop.className "h-full rounded-full bg-primary transition-all duration-500"
                            prop.style [ style.width (length.percent (step_fraction model step status * 100.0)) ]
                        ]
                    ]
                ]
                Html.div [
                    prop.className "mt-2 ml-5 flex flex-wrap gap-1.5"
                    prop.children [
                        for index, label in List.indexed (substeps model.Config step) do
                            let state = sub_state status model.Current step index
                            Html.span [
                                prop.className (
                                    if state = "pending" then "rounded-full bg-muted px-2 py-0.5 text-xs text-muted-foreground"
                                    else "rounded-full bg-muted px-2 py-0.5 text-xs text-foreground"
                                )
                                prop.text (
                                    match state with
                                    | "done" -> "✓ " + label
                                    | "running" -> "● " + label
                                    | _ -> label
                                )
                            ]
                    ]
                ]
            ]
        ]

    let public view (model: Model) (dispatch: Msg -> unit) : ReactElement =
        Html.div [
            prop.className "grid h-full min-h-0 grid-cols-1 gap-4 md:grid-cols-[minmax(280px,360px)_1fr]"
            prop.children [
                Html.section [
                    prop.className "flex min-h-0 flex-col gap-4 overflow-auto p-4"
                    prop.children [
                        Html.div [
                            prop.className "flex items-center gap-4"
                            prop.children [
                                ring model
                                Html.div [
                                    prop.children [
                                        Html.h2 [
                                            prop.className "text-lg font-semibold"
                                            prop.text (
                                                if model.Ready then "Ready"
                                                elif model.Failed then "Failed"
                                                else "Generating…"
                                            )
                                        ]
                                        Html.p [ prop.className "text-xs leading-relaxed text-muted-foreground"; prop.text (sentence model) ]
                                    ]
                                ]
                            ]
                        ]
                        if TailorConfig.writes_cover model.Config then
                            stats_row model.Stats
                        Html.ol [
                            prop.className "flex flex-col divide-y divide-dashed"
                            prop.children [
                                for stage in model.Steps do
                                    stage_row model stage
                            ]
                        ]
                        if model.Failed then
                            Html.div [
                                prop.className "rounded-lg border border-destructive px-3 py-2 text-xs text-destructive"
                                prop.text model.Status
                            ]
                        Html.div [
                            prop.className "mt-auto flex justify-end"
                            prop.children [
                                if model.Ready then
                                    Html.a [
                                        prop.href $"/tailor/{model.JobId}/documents"
                                        prop.className "inline-flex h-9 items-center justify-center rounded-md bg-primary px-4 text-sm font-medium text-primary-foreground hover:bg-primary/90"
                                        prop.text "View documents →"
                                    ]
                                else
                                    Html.none
                            ]
                        ]
                    ]
                ]
                TailorLogs.view
                    (FilterPicked >> dispatch)
                    (SearchTyped >> dispatch)
                    (FollowChanged >> dispatch)
                    model.Filter
                    model.Search
                    model.Follow
                    (not model.Ready && not model.Failed)
                    model.Logs
            ]
        ]

    let public mount_and_run (target: string) (job_id: System.Guid) (config: TailorConfig) : unit =
        Program.mkProgram (init job_id config) update view
        |> IslandRuntime.run target
