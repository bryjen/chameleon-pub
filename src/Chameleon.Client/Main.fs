module Chameleon.Client.Main

open Browser.Dom
open Chameleon.Common

// Client-side dispatcher-style component mounter.
// Convention is that the server requests components by rendering elements carrying a serialized `Component` in the
// <c>Mounts.attrName</c> attribute. Each such element is mounted into by its own id.
// IslandRuntime owns React roots and tears them down on HTMX cleanup before remounting after swaps.

let dispatch (target: string) (comp: Component) : unit =
    match comp with
    | Counter ->
        ClientButtonSample.mount_and_run target
    | TailorJob (jobId, config) ->
        TailorJob.mount_and_run target jobId config
    | SelectMenu spec ->
        SelectMenu.mount_and_run target spec
    | Overlay spec ->
        Overlay.mount_and_run target spec
    | CoverEditor (run_id, text) ->
        CoverEditor.mount_and_run target run_id text
    | AtsPanel report ->
        AtsPanel.mount_and_run target report
    | DetectorPanel report ->
        DetectorPanel.mount_and_run target report

IslandRuntime.bind_htmx dispatch
IslandRuntime.boot dispatch document
