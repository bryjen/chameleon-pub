namespace Chameleon.Client

open Feliz
open Feliz.Shadcn

[<RequireQualifiedAccess>]
module TailorLogs =
    open Browser.Types
    open Chameleon.Common.Types

    type Filter =
        | All
        | Warnings
        | Errors

    let private step_name (step: TailorStep) =
        match step with
        | Raw -> "raw"
        | Humanize -> "humanize"
        | Touchup -> "touchup"
        | Render -> "render"
        | AtsScan -> "ats"

    let private level_label (level: LogLevel) =
        match level with
        | Debug -> "DEBUG"
        | Info -> "INFO"
        | Warn -> "WARN"
        | Error -> "ERROR"

    let private level_class (level: LogLevel) =
        match level with
        | Debug -> "text-neutral-500"
        | Info -> "text-neutral-400"
        | Warn -> "text-amber-300"
        | Error -> "text-red-400"

    let private message_class (level: LogLevel) =
        match level with
        | Warn -> "min-w-0 whitespace-pre-wrap text-amber-300"
        | Error -> "min-w-0 whitespace-pre-wrap text-red-400"
        | Debug -> "min-w-0 whitespace-pre-wrap text-neutral-400"
        | Info -> "min-w-0 whitespace-pre-wrap"

    let private seconds (ms: int) =
        (float ms / 1000.0).ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + "s"

    let private shows (filter: Filter) (search: string) (entry: TailorLog) =
        let level_matches =
            match filter with
            | All -> true
            | Warnings -> entry.Level = Warn
            | Errors -> entry.Level = Error
        let needle = search.Trim().ToLower()
        level_matches
        && (needle = ""
            || $"{step_name entry.Step} {level_label entry.Level} {entry.Message}".ToLower().Contains needle)

    let private row (index: int) (entry: TailorLog) =
        Html.div [
            prop.key index
            prop.className "log-row flex items-start gap-2.5 px-3.5"
            prop.children [
                Html.span [ prop.className "w-14 shrink-0 whitespace-nowrap text-neutral-500"; prop.text (seconds entry.ElapsedMs) ]
                Html.span [ prop.className "w-16 shrink-0 whitespace-nowrap text-sky-300"; prop.text (step_name entry.Step) ]
                Html.span [
                    prop.className ("w-12 shrink-0 whitespace-nowrap " + level_class entry.Level)
                    prop.text (level_label entry.Level)
                ]
                Html.span [ prop.className (message_class entry.Level); prop.text entry.Message ]
            ]
        ]

    /// `follow` keeps the list pinned to the newest line; `on_follow` reports the user leaving or returning to it.
    let public view
            (on_filter: Filter -> unit)
            (on_search: string -> unit)
            (on_follow: bool -> unit)
            (filter: Filter)
            (search: string)
            (follow: bool)
            (live: bool)
            (logs: TailorLog list)
            : ReactElement =
        let warnings = logs |> List.filter (fun entry -> entry.Level = Warn) |> List.length
        let shown = logs |> List.indexed |> List.filter (snd >> shows filter search)
        let filter_button (value: Filter) (label: string) =
            Shadcn.button [
                prop.type'.button
                prop.custom ("variant", (if value = filter then "default" else "ghost"))
                prop.custom ("size", "sm")
                prop.custom ("aria-pressed", (value = filter))
                prop.onClick (fun _ -> on_filter value)
                prop.text label
            ]
        Html.section [
            prop.className "flex min-h-0 flex-col overflow-hidden rounded-xl border bg-neutral-950 text-neutral-200"
            prop.children [
                Html.div [
                    prop.className "flex flex-wrap items-center gap-3 border-b border-neutral-800 px-3.5 py-2.5"
                    prop.children [
                        Html.h2 [ prop.className "text-sm font-semibold"; prop.text "Logs" ]
                        Html.span [
                            prop.className "text-xs text-neutral-500"
                            prop.text (
                                match warnings with
                                | 0 -> $"{logs.Length} lines"
                                | 1 -> $"{logs.Length} lines · 1 warning"
                                | _ -> $"{logs.Length} lines · {warnings} warnings"
                            )
                        ]
                        Html.div [
                            prop.className "ml-auto flex gap-1"
                            prop.children [
                                filter_button All "All"
                                filter_button Warnings "Warnings"
                                filter_button Errors "Errors"
                            ]
                        ]
                        Html.input [
                            prop.type'.search
                            prop.className "h-8 w-44 rounded-md border border-neutral-800 bg-transparent px-2.5 text-xs outline-none focus-visible:border-ring"
                            prop.placeholder "Search logs"
                            prop.ariaLabel "Search logs"
                            prop.value search
                            prop.onChange (fun (value: string) -> on_search value)
                        ]
                    ]
                ]
                Html.div [
                    prop.className "min-h-0 flex-1 overflow-auto py-2 font-mono text-xs leading-relaxed"
                    prop.ref (fun (el: Element) ->
                        if follow && not (isNull el) then
                            el.scrollTop <- el.scrollHeight)
                    prop.onScroll (fun ev ->
                        let el = ev.target :?> HTMLElement
                        let at_bottom = el.scrollHeight - el.scrollTop - el.clientHeight < 24.0
                        if at_bottom <> follow then on_follow at_bottom)
                    prop.children [
                        for index, entry in shown do
                            row index entry
                        if List.isEmpty shown && not (List.isEmpty logs) then
                            Html.div [ prop.className "px-3.5 text-neutral-500"; prop.text "No matching lines." ]
                        if live then
                            Html.div [ prop.className "px-3.5 text-emerald-400"; prop.text "▍" ]
                    ]
                ]
            ]
        ]
