module Chameleon.Client.IslandRuntime

open System.Collections.Generic
open Browser.Dom
open Browser.Types
open Elmish
open Elmish.React
open Fable.Core
open Fable.Core.JsInterop
open Thoth.Json.JavaScript
open Chameleon.Common

/// Owns React roots for Elmish islands so HTMX can tear them down before it
/// deletes their host nodes (portals / scroll-lock included).

[<Import("createRoot", "react-dom/client")>]
let private create_root (_el: Element) : obj = jsNative

let private unmounts = Dictionary<string, unit -> unit>()

let private try_unmount (id: string) : unit =
    match unmounts.TryGetValue id with
    | false, _ -> ()
    | true, dispose ->
        unmounts.Remove id |> ignore
        dispose ()

/// Drop the React root for a mount id. Safe if already gone.
let public unmount (id: string) : unit = try_unmount id

/// Unmount every island whose host is inside (or is) this node.
let public unmount_inside (node: Node) : unit =
    let doomed =
        unmounts.Keys
        |> Seq.filter (fun id ->
            match document.getElementById id with
            | null -> true
            | el -> node.contains el)
        |> Seq.toArray
    for id in doomed do
        try_unmount id

/// Like Program.withReactSynchronous + run, but the root is registered for HTMX cleanup.
let public run (target: string) (program: Program<'arg, 'model, 'msg, 'view>) : unit =
    try_unmount target
    match document.getElementById target with
    | null -> console.error ($"IslandRuntime: missing mount #{target}")
    | el ->
        let root = create_root el
        let render =
            lazyView2With
                (fun x y -> obj.ReferenceEquals(x, y))
                (Program.view program)
        let set_state model dispatch =
            root?render (render model dispatch) |> ignore
        program
        |> Program.withSetState set_state
        |> Program.run
        unmounts.[target] <- fun () -> root?unmount () |> ignore

type private Boot = string -> Component -> unit

[<Emit("$0.querySelectorAll($1)")>]
let private query_all (_root: obj) (_sel: string) : NodeList = jsNative

let public boot (dispatch: Boot) (root: obj) : unit =
    if not (isNull root) then
        let nodes = query_all root $"[{Mounts.attr_name}]"
        for i in 0 .. nodes.length - 1 do
            let el = unbox<HTMLElement> (nodes.[i])
            if not (isNull el.id) && el.id <> "" && not (unmounts.ContainsKey el.id) then
                match Decode.fromString Codecs.componentDecoder (el.getAttribute Mounts.attr_name) with
                | Ok comp -> dispatch el.id comp
                | Error err -> console.error err

let private on_before_cleanup (ev: Event) : unit =
    let elt : HTMLElement = ev?detail?elt
    if not (isNull elt) then
        unmount_inside elt

let private on_after_swap (dispatch: Boot) (ev: Event) : unit =
    let elt : obj = ev?detail?elt
    boot dispatch elt

let mutable private htmx_bound = false

/// Listen once for HTMX host teardown and remount freshly swapped data-mount nodes.
let public bind_htmx (dispatch: Boot) : unit =
    if not htmx_bound then
        htmx_bound <- true
        document.body.addEventListener ("htmx:beforeCleanupElement", unbox on_before_cleanup)
        document.body.addEventListener (
            "htmx:afterSwap",
            unbox (fun (ev: Event) -> on_after_swap dispatch ev)
        )
