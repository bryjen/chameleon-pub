// htmx support unclear: the script binds once on load and does not re-attach after a swap.
/// The list of previous runs: plain links, with motion added by `WebRoot/run-list.js`.
module Chameleon.Server.Components.RunList

open Giraffe.ViewEngine

type RunItem =
    { Label: string
      Detail: string
      Status: string
      Href: string
      Active: bool }

let private item_node (item: RunItem) : XmlNode =
    a [ _href item.Href
        attr "data-slot" "run-list-item"
        attr "data-status" item.Status
        if item.Active then attr "aria-current" "page" ] [
        span [ _class "min-w-0 flex-1" ] [
            span [ _class "block font-mono text-xs font-semibold text-foreground" ] [ encodedText item.Label ]
            span [ _class "mt-1 block truncate text-xs text-muted-foreground" ] [ encodedText item.Detail ]
        ]
        span [ attr "data-slot" "run-list-status"; _class "shrink-0 text-[10px] text-muted-foreground" ] [
            encodedText item.Status
        ]
    ]

let public run_list (items: RunItem list) : XmlNode =
    div [ attr "data-slot" "run-list"; _class "flex min-h-0 flex-1 flex-col" ] [
        nav [ attr "data-slot" "run-list-viewport"; attr "aria-label" "Previous runs" ] [
            span [ attr "data-slot" "run-list-indicator"; attr "aria-hidden" "true" ] []
            yield! List.map item_node items
        ]
        script [ _src "/run-list.js" ] []
    ]
