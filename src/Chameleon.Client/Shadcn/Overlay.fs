module Chameleon.Client.Overlay

open Browser.Dom
open Browser.Types
open Elmish
open Fable.Core
open Feliz
open Feliz.Shadcn
open Chameleon.Common

[<Emit("window.htmx && window.htmx.process($0)")>]
let private htmx_process (el: HTMLElement) : unit = jsNative

let private park (mountId: string) (slot: string) =
    match document.getElementById mountId, document.getElementById $"{mountId}-{slot}" with
    | null, _ -> ()
    | _, null -> ()
    | mount, source ->
        source.classList.add "hidden" |> ignore
        mount.parentElement.appendChild source |> ignore

[<ReactComponent>]
let private Host (mountId: string) (slot: string) (parkOnClose: bool) =
    let mutable node : HTMLElement = Unchecked.defaultof<_>
    let elementId = $"{mountId}-{slot}"
    // Trigger hosts must shrink-wrap: a block Host stretches Radix Trigger
    // (often an <a>/<button>) to full row width, so popovers/hover cards
    // anchor to the wrong center.
    let fitTrigger = slot = "trigger"
    React.useLayoutEffect (
        (fun () ->
            if not (isNull node) then
                match document.getElementById elementId with
                | null -> ()
                | source ->
                    source.classList.remove "hidden" |> ignore
                    if source.parentElement <> node then
                        node.appendChild source |> ignore
            if parkOnClose then (fun () -> park mountId slot) else (fun () -> ())),
        [||]
    )
    Html.span [
        if fitTrigger then prop.className "inline-flex w-fit"
        prop.ref (fun el -> if not (isNull el) then node <- unbox el)
    ]

[<ReactComponent>]
let private ProcessHtmx () =
    let mutable node : HTMLElement = Unchecked.defaultof<_>
    React.useLayoutEffect (fun () ->
        if not (isNull node) && not (isNull node.parentElement) then
            htmx_process node.parentElement
    )
    Html.span [ prop.ref (fun el -> if not (isNull el) then node <- unbox el) ]

type private Model = { Open: bool }

type private Msg = SetOpen of bool

let private init () = { Open = false }

let private update (_target: string) (msg: Msg) (_model: Model) =
    match msg with
    | SetOpen open' -> { Open = open' }

let private side_name (side: OverlaySide) =
    match side with
    | Top -> "top"
    | Right -> "right"
    | Bottom -> "bottom"
    | Left -> "left"

let private dialog_view (target: string) (spec: OverlaySpec) (model: Model) (dispatch: Msg -> unit) =
    let heading =
        match spec.Title with
        | Some text -> Shadcn.dialogHeader [ Shadcn.dialogTitle text ]
        | None -> Html.none
    let content : ReactElement list = [
        heading
        Host target "body" true
    ]
    Shadcn.dialog [
        dialog.open' model.Open
        dialog.onOpenChange (SetOpen >> dispatch)
        prop.children [
            Shadcn.dialogTrigger [ Host target "trigger" false ]
            Shadcn.dialogContent content
        ]
    ]

let private alert_view (target: string) (spec: OverlaySpec) (model: Model) (dispatch: Msg -> unit) =
    let heading =
        match spec.Title with
        | Some text -> Shadcn.alertDialogHeader [ Shadcn.alertDialogTitle text ]
        | None -> Html.none
    let content : ReactElement list = [
        heading
        Host target "body" true
    ]
    Shadcn.alertDialog [
        alertDialog.open' model.Open
        alertDialog.onOpenChange (SetOpen >> dispatch)
        prop.children [
            Shadcn.alertDialogTrigger [ Host target "trigger" false ]
            Shadcn.alertDialogContent content
        ]
    ]

let private sheet_view (target: string) (side: OverlaySide) (spec: OverlaySpec) (model: Model) (dispatch: Msg -> unit) =
    let heading =
        match spec.Title with
        | Some text -> Shadcn.sheetHeader [ Shadcn.sheetTitle text ]
        | None -> Html.none
    let content : ReactElement list = [
        heading
        Host target "body" true
    ]
    Shadcn.sheet [
        prop.custom ("open", model.Open)
        prop.custom ("onOpenChange", SetOpen >> dispatch)
        prop.children [
            Shadcn.sheetTrigger [ Host target "trigger" false ]
            Shadcn.sheetContent [
                prop.custom ("side", side_name side)
                prop.children content
            ]
        ]
    ]

/// Like the sheet, but it can be dragged shut. The body scrolls, because a top or bottom drawer stops short of
/// the full height.
let private drawer_view (target: string) (side: OverlaySide) (spec: OverlaySpec) (model: Model) (dispatch: Msg -> unit) =
    let heading =
        match spec.Title with
        | Some text -> Shadcn.drawerHeader [ Shadcn.drawerTitle text ]
        | None -> Html.none
    let content : ReactElement list = [
        heading
        Html.div [
            prop.className "min-h-0 overflow-y-auto px-4 pb-4"
            prop.children [ Host target "body" true ]
        ]
    ]
    Shadcn.drawer [
        prop.custom ("direction", side_name side)
        prop.custom ("open", model.Open)
        prop.custom ("onOpenChange", SetOpen >> dispatch)
        prop.children [
            Shadcn.drawerTrigger [ Host target "trigger" false ]
            Shadcn.drawerContent content
        ]
    ]

let private tooltip_view (target: string) (model: Model) (dispatch: Msg -> unit) =
    Shadcn.tooltipProvider [
        prop.custom ("delayDuration", 0)
        prop.children [
            Shadcn.tooltip [
                tooltip.open' model.Open
                tooltip.onOpenChange (SetOpen >> dispatch)
                prop.children [
                    Shadcn.tooltipTrigger [ Host target "trigger" false ]
                    Shadcn.tooltipContent [ Host target "body" true ]
                ]
            ]
        ]
    ]

let private hover_view (target: string) (spec: OverlaySpec) (model: Model) (dispatch: Msg -> unit) =
    let heading =
        match spec.Title with
        | Some text -> Html.div [ prop.className "text-sm font-semibold"; prop.text text ]
        | None -> Html.none
    let content : ReactElement list = [
        heading
        Host target "body" true
    ]
    Shadcn.hoverCard [
        prop.custom ("openDelay", 0)
        prop.custom ("closeDelay", 100)
        prop.children [
            Shadcn.hoverCardTrigger [ Host target "trigger" false ]
            Shadcn.hoverCardContent content
        ]
    ]

let private menu_item (item: OverlayItem) =
    Shadcn.dropdownMenuItem [
        for key, value in item.Attrs do
            prop.custom (key, value)
        prop.children [ Html.text item.Label ]
    ]

let private menu_view (target: string) (spec: OverlaySpec) (model: Model) (dispatch: Msg -> unit) =
    let items : ReactElement list = [
        for item in spec.Items do
            menu_item item
        ProcessHtmx ()
    ]
    Shadcn.dropdownMenu [
        dropdownMenu.open' model.Open
        dropdownMenu.onOpenChange (SetOpen >> dispatch)
        prop.children [
            Shadcn.dropdownMenuTrigger [ Host target "trigger" false ]
            Shadcn.dropdownMenuContent items
        ]
    ]

let private view (target: string) (spec: OverlaySpec) (model: Model) (dispatch: Msg -> unit) =
    match spec.Kind with
    | Dialog -> dialog_view target spec model dispatch
    | AlertDialog -> alert_view target spec model dispatch
    | Sheet side -> sheet_view target side spec model dispatch
    | Drawer side -> drawer_view target side spec model dispatch
    | Tooltip -> tooltip_view target model dispatch
    | HoverCard -> hover_view target spec model dispatch
    | Menu -> menu_view target spec model dispatch

let public mount_and_run (target: string) (spec: OverlaySpec) : unit =
    Program.mkSimple init (update target) (view target spec)
    |> IslandRuntime.run target
