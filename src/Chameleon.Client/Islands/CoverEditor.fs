namespace Chameleon.Client

open Browser.Dom
open Browser.Types
open Elmish
open Fable.Core
open Fable.Core.JsInterop
open Feliz
open Feliz.Shadcn

[<RequireQualifiedAccess>]
module CoverEditor =
    open System

    type Compile =
        | Idle
        | Compiling
        | Failed of message: string

    type Model =
        { RunId: Guid
          InitialText: string
          Text: string
          Vim: bool
          Mode: string
          Compile: Compile
          /// Bumped after each compile, so the preview loads the new file.
          Version: int }

    type Msg =
        | TextChanged of string
        | VimToggled of bool
        | ModeChanged of string
        | Recompile
        | Compiled of Result<unit, string>

    [<Import("buttonVariants", "@/components/ui/button")>]
    let private button_classes (_options: obj) : string = jsNative

    let private cover_source
            (initial_text: string)
            (vim: bool)
            (on_text: string -> unit)
            (on_mode: string -> unit)
            : ReactElement =
        Feliz.Shadcn.ReactCompat.createElement (
            import "CoverSource" "@/components/cover-source",
            createObj [
                "initialText" ==> initial_text
                "vim" ==> vim
                "onText" ==> on_text
                "onMode" ==> on_mode
            ])

    let private save (run_id: Guid, text: string) : JS.Promise<Result<unit, string>> =
        promise {
            let! response =
                Fetch.fetchUnsafe $"/tailor/{run_id}/edit/cover" [
                    Fetch.Types.Method Fetch.Types.HttpMethod.POST
                    Fetch.Types.Body !^text
                ]
            if response.Ok then
                return Ok ()
            else
                let! message = response.text ()
                return Error message
        }

    let private init (run_id: Guid) (text: string) () : Model * Cmd<Msg> =
        { RunId = run_id
          InitialText = text
          Text = text
          Vim = true
          Mode = "normal"
          Compile = Idle
          Version = 0 },
        Cmd.none

    let private update (msg: Msg) (model: Model) : Model * Cmd<Msg> =
        match msg with
        | TextChanged text -> { model with Text = text }, Cmd.none
        | VimToggled vim -> { model with Vim = vim; Mode = "normal" }, Cmd.none
        | ModeChanged mode -> { model with Mode = mode }, Cmd.none
        | Recompile when model.Compile = Compiling -> model, Cmd.none
        | Recompile ->
            { model with Compile = Compiling },
            Cmd.OfPromise.either
                save
                (model.RunId, model.Text)
                Compiled
                (fun _ -> Compiled (Error "Could not reach the server. Nothing was saved."))
        | Compiled (Ok ()) -> { model with Compile = Idle; Version = model.Version + 1 }, Cmd.none
        | Compiled (Error message) -> { model with Compile = Failed message }, Cmd.none

    /// Ctrl+Enter is taken in the capture phase, before the editor's Vim keys see it.
    let private shortcut (_: Model) : Sub<Msg> =
        let start (dispatch: Dispatch<Msg>) =
            let on_key (event: Event) =
                let key = event :?> KeyboardEvent
                if (key.ctrlKey || key.metaKey) && key.key = "Enter" then
                    key.preventDefault ()
                    key.stopPropagation ()
                    dispatch Recompile
            window.addEventListener ("keydown", on_key, true)
            { new IDisposable with
                member _.Dispose() = window.removeEventListener ("keydown", on_key, true) }
        [ [ "shortcut" ], start ]

    let private spinner (class_name: string) =
        Html.span [
            prop.ariaHidden true
            prop.className $"inline-block animate-spin rounded-full border-2 border-current border-t-transparent {class_name}"
        ]

    let private toolbar (model: Model) (dispatch: Msg -> unit) =
        let compiling = model.Compile = Compiling
        Html.header [
            prop.className "flex shrink-0 flex-wrap items-center gap-3 border-b bg-card px-3.5 py-2"
            prop.children [
                // A plain link with the Button's classes: the wrapper cannot pass a single child to `asChild`.
                Html.a [
                    prop.href $"/tailor/{model.RunId}/documents"
                    prop.className (button_classes (createObj [ "variant" ==> "outline"; "size" ==> "sm" ]))
                    prop.text "← Back to Tailor"
                ]
                Html.h1 [ prop.className "text-sm font-semibold"; prop.text "Cover letter · Touch-up" ]
                Html.span [
                    prop.role "status"
                    prop.className "ml-auto text-xs text-destructive"
                    prop.text (
                        match model.Compile with
                        | Failed message -> message
                        | Idle
                        | Compiling -> "")
                ]
                Shadcn.button [
                    prop.type'.button
                    prop.custom ("size", "sm")
                    prop.disabled compiling
                    prop.title "Save and compile (Ctrl+Enter)"
                    prop.onClick (fun _ -> dispatch Recompile)
                    prop.children [
                        if compiling then spinner "size-3.5"
                        Html.span [ prop.key "label"; prop.text (if compiling then "Recompiling" else "Recompile") ]
                    ]
                ]
            ]
        ]

    let private pane_head (title: string) (extra: string) =
        Html.div [
            prop.className "flex h-9 shrink-0 items-center justify-between border-b bg-card px-3 text-xs text-muted-foreground"
            prop.children [
                Html.span [ prop.className "font-medium tracking-wide uppercase"; prop.text title ]
                Html.span [ prop.text extra ]
            ]
        ]

    let private vim_bar (model: Model) (dispatch: Msg -> unit) =
        Html.div [
            prop.className "flex h-9 shrink-0 items-center gap-2 border-b px-3 text-xs"
            prop.children [
                Html.label [
                    prop.className "flex cursor-pointer items-center gap-2"
                    prop.children [
                        Html.span [
                            prop.custom ("data-slot", "switch")
                            prop.custom ("data-size", "sm")
                            prop.children [
                                Html.input [
                                    prop.type'.checkbox
                                    prop.role "switch"
                                    prop.custom ("data-slot", "switch-input")
                                    prop.isChecked model.Vim
                                    prop.onChange (fun (value: bool) -> dispatch (VimToggled value))
                                ]
                                Html.span [ prop.custom ("data-slot", "switch-thumb") ]
                            ]
                        ]
                        Html.span [ prop.text "Vim mode" ]
                    ]
                ]
                if model.Vim then
                    Html.span [
                        prop.className "ml-auto font-mono text-muted-foreground"
                        prop.text (if model.Mode = "vline" then "V-LINE" else model.Mode.ToUpperInvariant())
                    ]
            ]
        ]

    let private view (model: Model) (dispatch: Msg -> unit) : ReactElement =
        let words = model.Text.Split([| ' '; '\n'; '\t' |], StringSplitOptions.RemoveEmptyEntries).Length
        React.Fragment [
            toolbar model dispatch
            Html.main [
                prop.className "grid min-h-0 flex-1 grid-cols-1 grid-rows-2 gap-px bg-border min-[900px]:grid-cols-2 min-[900px]:grid-rows-1"
                prop.children [
                    Html.section [
                        prop.ariaLabel "Source"
                        prop.className "flex min-h-0 min-w-0 flex-col bg-background"
                        prop.children [
                            pane_head "Source" $"{words} words"
                            vim_bar model dispatch
                            cover_source model.InitialText model.Vim (TextChanged >> dispatch) (ModeChanged >> dispatch)
                        ]
                    ]
                    Html.section [
                        prop.ariaLabel "Preview"
                        prop.className "flex min-h-0 min-w-0 flex-col bg-background"
                        prop.children [
                            pane_head "Preview" ""
                            Html.div [
                                prop.className "relative min-h-0 flex-1"
                                prop.children [
                                    Html.iframe [
                                        prop.key model.Version
                                        prop.src $"/tailor/{model.RunId}/pdf/cover?v={model.Version}#view=FitH&navpanes=0"
                                        prop.title "Cover letter PDF"
                                        prop.className "block h-full w-full border-0 bg-muted"
                                    ]
                                    if model.Compile = Compiling then
                                        Html.div [
                                            prop.className "absolute inset-0 flex items-center justify-center bg-background/70"
                                            prop.children [ spinner "size-8" ]
                                        ]
                                ]
                            ]
                        ]
                    ]
                ]
            ]
        ]

    let public mount_and_run (target: string) (run_id: Guid) (text: string) : unit =
        Program.mkProgram (init run_id text) update view
        |> Program.withSubscription shortcut
        |> IslandRuntime.run target
