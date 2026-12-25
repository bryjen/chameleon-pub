namespace Chameleon.Server.Components

module Accordion =

    open Giraffe.ViewEngine
    open Classes

    /// Items that share a group name keep one panel open. None lets several stay open.
    let public accordion_item (group: string option) (opened: bool) (disabled: bool) (extra: XmlAttribute list) (children: XmlNode list) : XmlNode =
        let name_attr =
            match group with
            | Some name when not disabled -> [ attr "name" name ]
            | _ -> []
        let flags =
            [ if opened && not disabled then attr "open" "open"
              if disabled then attr "data-disabled" "true" ]
            @ name_attr
        tag "details" (
            attrs "" ([ attr "data-slot" "accordion-item" ] @ flags) extra
        ) children

    let private caret =
        tag "svg" [
            attr "xmlns" "http://www.w3.org/2000/svg"
            attr "viewBox" "0 0 256 256"
            attr "fill" "currentColor"
            attr "aria-hidden" "true"
            attr "data-slot" "accordion-indicator"
        ] [
            tag "path" [
                attr "d" "M213.66,101.66l-80,80a8,8,0,0,1-11.32,0l-80-80A8,8,0,0,1,53.66,90.34L128,164.69l74.34-74.35a8,8,0,0,1,11.32,11.32Z"
            ] []
        ]

    let public accordion_trigger (extra: XmlAttribute list) (children: XmlNode list) : XmlNode =
        tag "summary" (
            attrs "" [ attr "data-slot" "accordion-trigger"; attr "data-profile" "accordion-trigger" ] extra
        ) [
            span [] children
            caret
        ]

    /// The panel wraps its children the way Siteplane's AccordionPanel does.
    let public accordion_content (extra: XmlAttribute list) (children: XmlNode list) : XmlNode =
        div (attrs "" [ attr "data-slot" "accordion-panel" ] extra) [
            div [] children
        ]

    let private bind_script =
        script [] [
            rawText """
(function () {
  var script = document.currentScript;
  var root = script && script.parentElement;
  if (!root) return;
  root.querySelectorAll('[data-slot="accordion-item"]').forEach(function (item) {
    var summary = item.querySelector('[data-slot="accordion-trigger"]');
    if (!summary) return;
    var sync = function () {
      summary.setAttribute('aria-expanded', item.open ? 'true' : 'false');
    };
    sync();
    summary.addEventListener('click', function (event) {
      if (item.getAttribute('data-disabled') === 'true') event.preventDefault();
    });
    item.addEventListener('toggle', sync);
  });
  if (script) script.remove();
})();
"""
        ]

    let public accordion (extra: XmlAttribute list) (children: XmlNode list) : XmlNode =
        div (attrs "" [ attr "data-slot" "accordion" ] extra) (children @ [ bind_script ])

module Collapsible =

    open Giraffe.ViewEngine
    open Classes

    let public collapsible (extra: XmlAttribute list) (children: XmlNode list) : XmlNode =
        tag "details" (attrs "group" [ attr "data-slot" "collapsible" ] extra) children

    let public collapsible_trigger (extra: XmlAttribute list) (children: XmlNode list) : XmlNode =
        tag "summary" (
            attrs "cursor-pointer list-none [&::-webkit-details-marker]:hidden" [ attr "data-slot" "collapsible-trigger" ] extra
        ) children

    let public collapsible_content (extra: XmlAttribute list) (children: XmlNode list) : XmlNode =
        div (attrs "" [ attr "data-slot" "collapsible-content" ] extra) children

module Overlay =

    open System
    open Giraffe.ViewEngine
    open Thoth.Json.System.Text.Json
    open Chameleon.Common

    let public item (label: string) (extra: XmlAttribute list) : OverlayItem =
        let attrs =
            extra
            |> List.choose (function
                | KeyValue (key, value) -> Some (key, value)
                | Boolean _ -> None)
        { Label = label; Attrs = attrs }

    let private mount
        (kind: OverlayKind)
        (title: string option)
        (items: OverlayItem list)
        (trigger: XmlNode list)
        (body: XmlNode list)
        : XmlNode =
        let id = $"m-{Guid.NewGuid():N}"
        let spec : OverlaySpec = { Title = title; Kind = kind; Items = items }
        let encoded = Encode.toString 0 (Codecs.componentEncoder (Component.Overlay spec))
        div [] [
            // inline-flex so Radix Trigger (wrapping this node) does not stretch
            // full row width and mis-anchor hover cards / tooltips / menus.
            div [ _id $"{id}-trigger"; _class "inline-flex w-fit" ] trigger
            div [ _id $"{id}-body"; _class "hidden" ] body
            div [ _id id; attr Mounts.attr_name encoded ] []
        ]

    let public dialog trigger title body =
        mount Dialog (Some title) [] trigger body

    let public alert_dialog trigger title body =
        mount AlertDialog (Some title) [] trigger body

    let public sheet side trigger title body =
        mount (Sheet side) (Some title) [] trigger body

    let public drawer side trigger title body =
        mount (Drawer side) (Some title) [] trigger body

    let public tooltip trigger body =
        mount Tooltip None [] trigger body

    let public hover_card trigger title body =
        mount HoverCard (Some title) [] trigger body

    let public menu trigger items =
        mount Menu None items trigger []
