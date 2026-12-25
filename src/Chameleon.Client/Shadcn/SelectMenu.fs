module Chameleon.Client.SelectMenu

open Browser.Dom
open Browser.Types
open Elmish
open Fable.Core
open Feliz
open Feliz.Shadcn
open Chameleon.Common

[<Emit("new Event('change', { bubbles: true })")>]
let private bubbling_change () : Event = jsNative

let private write_input (target: string) (value: string) =
    let el = document.getElementById $"{target}-value"
    if not (isNull el) then
        let input = el :?> HTMLInputElement
        input.value <- value
        input.dispatchEvent (bubbling_change ()) |> ignore

let private label_of (spec: SelectMenuSpec) (value: string) =
    if value = "" then
        spec.Placeholder
    else
        spec.Entries
        |> List.collect (function
            | Item (item_value, item_label) -> [ item_value, item_label ]
            | Group (_, items) -> items)
        |> List.tryFind (fun (item_value, _) -> item_value = value)
        |> Option.map snd
        |> Option.defaultValue spec.Placeholder

type private Model = { Open: bool; Value: string }

type private Msg =
    | SetOpen of bool
    | Pick of string

/// A form reset does not restore a hidden input that script has written to, so go back to the starting value here.
let private on_form_reset (target: string) (initial: string) : Cmd<Msg> =
    Cmd.ofEffect (fun dispatch ->
        match document.getElementById $"{target}-value" with
        | null -> ()
        | el ->
            match (el :?> HTMLInputElement).form with
            | null -> ()
            | form -> form.addEventListener ("reset", fun _ -> dispatch (Pick initial)))

let private init (target: string) (spec: SelectMenuSpec) () =
    let initial = spec.Value |> Option.defaultValue ""
    { Open = false; Value = initial }, on_form_reset target initial

let private update (target: string) (msg: Msg) (model: Model) =
    match msg with
    | SetOpen open' -> { model with Open = open' }, Cmd.none
    | Pick value ->
        write_input target value
        { Open = false; Value = value }, Cmd.none

/// The row's icon (if it has one) followed by its label. Radix copies this into the closed box for the picked row.
let private row (spec: SelectMenuSpec) (value: string) (label: string) : ReactElement =
    match spec.Icons |> List.tryFind (fun (item_value, _) -> item_value = value) with
    | None -> Html.text label
    | Some (_, svg_markup) ->
        Html.span [
            prop.className "flex items-center gap-2"
            prop.children [
                Html.span [ prop.dangerouslySetInnerHTML svg_markup ]
                Html.text label
            ]
        ]

let private select_view (spec: SelectMenuSpec) (model: Model) (dispatch: Msg -> unit) : ReactElement =
    let trigger : ReactElement =
        Shadcn.selectTrigger [
            prop.className "w-full"
            prop.children [
                Shadcn.selectValue [ prop.placeholder spec.Placeholder ]
            ]
        ]
    let nodes : ReactElement list =
        spec.Entries
        |> List.map (function
            | Item (value, label) ->
                Shadcn.selectItem [ prop.value value; prop.children [ row spec value label ] ]
            | Group (label, items) ->
                let children : ReactElement list = [
                    Shadcn.selectLabel label
                    for value, item_label in items do
                        Shadcn.selectItem [ prop.value value; prop.children [ row spec value item_label ] ]
                ]
                Shadcn.selectGroup children)
    let content : ReactElement = Shadcn.selectContent nodes
    Shadcn.select [
        select.value model.Value
        select.onValueChange (Pick >> dispatch)
        prop.children [ trigger; content ]
    ]

let private choice (spec: SelectMenuSpec) (model: Model) (dispatch: Msg -> unit) (value: string, label: string) : ReactElement =
    Shadcn.commandItem [
        prop.key value
        prop.value value
        commandItem.onSelect (fun current -> dispatch (Pick current))
        prop.children [
            row spec value label
            Lucide.Check [
                svg.className (
                    "ml-auto "
                    + if model.Value = value then "opacity-100" else "opacity-0"
                )
            ]
        ]
    ]

let private combobox_view (spec: SelectMenuSpec) (model: Model) (dispatch: Msg -> unit) : ReactElement =
    let trigger : ReactElement =
        Shadcn.popoverTrigger [
            popoverTrigger.asChild
            prop.children [
                Shadcn.button [
                    button.variant.outline
                    prop.type'.button
                    prop.role "combobox"
                    prop.ariaExpanded model.Open
                    prop.className "w-full justify-between"
                    prop.children [
                        row spec model.Value (label_of spec model.Value)
                        Lucide.ChevronsUpDown [ svg.className "opacity-50" ]
                    ]
                ]
            ]
        ]
    let nodes : ReactElement list =
        spec.Entries
        |> List.map (function
            | Item (value, label) -> choice spec model dispatch (value, label)
            | Group (label, items) ->
                let children : ReactElement list = items |> List.map (choice spec model dispatch)
                Shadcn.commandGroup [
                    prop.custom ("heading", label)
                    prop.children children
                ])
    let list_children : ReactElement list =
        Shadcn.commandEmpty "No results." :: nodes
    let menu : ReactElement =
        Shadcn.popoverContent [
            prop.className "w-[var(--radix-popover-trigger-width)] p-0"
            prop.children [
                Shadcn.command [
                    Shadcn.commandInput [ prop.placeholder "Search..."; prop.className "h-9" ]
                    Shadcn.commandList list_children
                ]
            ]
        ]
    Shadcn.popover [
        popover.open' model.Open
        popover.onOpenChange (SetOpen >> dispatch)
        prop.children [ trigger; menu ]
    ]

let private view (spec: SelectMenuSpec) (model: Model) (dispatch: Msg -> unit) =
    match spec.Kind with
    | Select -> select_view spec model dispatch
    | Combobox -> combobox_view spec model dispatch

let public mount_and_run (target: string) (spec: SelectMenuSpec) : unit =
    Program.mkProgram (init target spec) (update target) (view spec)
    |> IslandRuntime.run target
