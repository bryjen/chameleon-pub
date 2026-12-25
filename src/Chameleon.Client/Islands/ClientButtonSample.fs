namespace Chameleon.Client

open Elmish
open Feliz

[<RequireQualifiedAccess>]
module ClientButtonSample =
    let hello name =
        printfn "Hello %s" name

    type Model = {
        Count: int }
    with
        static member Default : Model = { Count = 0 }
            
    type Msg =
        | Increment
        | Decrement
        | Reset
        
    let init (start : int) () : Model * Cmd<Msg> =
        { Model.Default with Count = start }, Cmd.none
        
    let update (msg: Msg) (model: Model) : Model * Cmd<Msg> =
        let new_model = 
            match msg with
            | Increment -> { model with Count = model.Count + 1 }
            | Decrement -> { model with Count = model.Count - 1 }
            | Reset -> Model.Default
        new_model, Cmd.none
        
    let view (model: Model) (dispatch: Msg -> unit) : ReactElement =
        let button_classes =
            [ "inline-flex items-center justify-center gap-2 whitespace-nowrap"         // layout
              "rounded-md text-sm font-medium"                                          // shape + type
              "transition-all active:scale-95"                                          // motion
              "focus-visible:outline-none focus-visible:ring-1 focus-visible:ring-ring" // focus
              "disabled:pointer-events-none disabled:opacity-50"                        // disabled
              "bg-primary text-primary-foreground shadow-xs hover:bg-primary/90"        // variant
              "h-6 px-2 py-2"                                                           // size
            ] |> String.concat " "
        Html.div [
            prop.className [
                "flex gap-2"
            ]
            prop.children [
                Html.p [
                    prop.text $"Clicked {model.Count} times."
                ]
                Html.button [
                    prop.className button_classes
                    prop.text "+"
                    prop.onClick (fun _ -> dispatch Increment)
                ]
                Html.button [
                    prop.className button_classes
                    prop.text "-"
                    prop.onClick (fun _ -> dispatch Decrement)
                ]
                Html.button [
                    prop.className button_classes
                    prop.text "reset"
                    prop.onClick (fun _ -> dispatch Reset)
                ]
            ]
        ]
        
    let public mount_and_run (target : string) : unit =
        Program.mkProgram (init 0) update view
        |> IslandRuntime.run target
