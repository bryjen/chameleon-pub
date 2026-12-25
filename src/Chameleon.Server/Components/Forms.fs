namespace Chameleon.Server.Components

/// How a text field shows keyboard focus. `Glow` is the default: the ring-coloured border plus the 3px ring.
/// `Quiet` shows nothing on focus (the border stays `border-input`), for large fields where the glow is distracting.
type FocusStyle =
    | Glow
    | Quiet

module FocusStyle =
    let internal classes (style: FocusStyle) : string =
        match style with
        | Glow -> "focus-visible:border-ring focus-visible:ring-[3px] focus-visible:ring-ring/50"
        | Quiet -> ""

module Label =

    open Giraffe.ViewEngine
    open Classes

    let private base_class =
        "flex items-center gap-2 text-sm leading-none font-medium select-none group-data-[disabled=true]:pointer-events-none group-data-[disabled=true]:opacity-50 peer-disabled:cursor-not-allowed peer-disabled:opacity-50"

    let public label (extra: XmlAttribute list) (children: XmlNode list) : XmlNode =
        Giraffe.ViewEngine.HtmlElements.label
            (attrs base_class [ attr "data-slot" "label" ] extra)
            children

module Input =

    open Giraffe.ViewEngine
    open Classes

    let private base_class =
        "h-9 w-full min-w-0 rounded-md border border-input bg-transparent px-3 py-1 text-base shadow-xs transition-[color,box-shadow] outline-none selection:bg-primary selection:text-primary-foreground file:inline-flex file:h-7 file:border-0 file:bg-transparent file:text-sm file:font-medium file:text-foreground placeholder:text-muted-foreground disabled:pointer-events-none disabled:cursor-not-allowed disabled:opacity-50 md:text-sm dark:bg-input/30 aria-invalid:border-destructive aria-invalid:ring-destructive/20 dark:aria-invalid:ring-destructive/40"

    let public input_with (focus: FocusStyle) (extra: XmlAttribute list) : XmlNode =
        Giraffe.ViewEngine.HtmlElements.input (attrs (base_class + " " + FocusStyle.classes focus) [ attr "data-slot" "input" ] extra)

    let public input (extra: XmlAttribute list) : XmlNode = input_with Glow extra

    let private has_placeholder (extra: XmlAttribute list) =
        extra
        |> List.exists (function
            | KeyValue (key, _) when key = "placeholder" -> true
            | _ -> false)

    /// Label rests inside the field and glides to the top once the input is focused or filled.
    /// A blank placeholder is added when the caller does not set one, so an empty field can be told apart.
    let public floating (id: string) (extra: XmlAttribute list) (label_nodes: XmlNode list) (description: XmlNode list) : XmlNode =
        let described =
            if List.isEmpty description then
                []
            else
                [ attr "aria-describedby" (id + "-description") ]
        let placeholder_attr =
            if has_placeholder extra then [] else [ attr "placeholder" " " ]
        div (attrs "" [ attr "data-slot" "field"; attr "data-label-placement" "floating" ] []) [
            Giraffe.ViewEngine.HtmlElements.label
                (attrs "" [ attr "data-slot" "field-label"; attr "for" id ] [])
                label_nodes
            div (attrs "" [ attr "data-slot" "input-control"; attr "data-label-placement" "floating" ] []) [
                Giraffe.ViewEngine.HtmlElements.input (
                    attrs
                        ""
                        ([ attr "data-slot" "input"; _id id ] @ described @ placeholder_attr)
                        extra
                )
            ]
            if not (List.isEmpty description) then
                p (attrs "" [ attr "data-slot" "field-description"; _id (id + "-description") ] []) description
        ]

module Textarea =

    open Giraffe.ViewEngine
    open Classes

    let private base_class =
        "flex field-sizing-content min-h-16 w-full rounded-md border border-input bg-transparent px-3 py-2 text-base shadow-xs transition-[color,box-shadow] outline-none placeholder:text-muted-foreground disabled:cursor-not-allowed disabled:opacity-50 aria-invalid:border-destructive aria-invalid:ring-destructive/20 md:text-sm dark:bg-input/30 dark:aria-invalid:ring-destructive/40"

    let public textarea_with (focus: FocusStyle) (extra: XmlAttribute list) (children: XmlNode list) : XmlNode =
        Giraffe.ViewEngine.HtmlElements.textarea (attrs (base_class + " " + FocusStyle.classes focus) [ attr "data-slot" "textarea" ] extra) children

    let public textarea (extra: XmlAttribute list) (children: XmlNode list) : XmlNode = textarea_with Glow extra children

module Checkbox =

    open Giraffe.ViewEngine
    open Classes

    /// Options stand 16 px apart, the same distance as a radio group.
    let public checkbox_group (extra: XmlAttribute list) (children: XmlNode list) : XmlNode =
        div (attrs "" [ attr "data-slot" "checkbox-group"; attr "role" "group" ] extra) children

    let private check =
        tag "svg" [
            attr "xmlns" "http://www.w3.org/2000/svg"
            attr "viewBox" "0 0 256 256"
            attr "fill" "none"
            attr "stroke" "currentColor"
            attr "stroke-linecap" "round"
            attr "stroke-linejoin" "round"
            attr "stroke-width" "36"
            attr "aria-hidden" "true"
        ] [
            tag "path" [ attr "d" "M40 144 96 200 224 72"; attr "pathLength" "24" ] []
        ]

    let public checkbox (extra: XmlAttribute list) : XmlNode =
        span [ attr "data-slot" "checkbox" ] [
            Giraffe.ViewEngine.HtmlElements.input (
                attrs "" [ _type "checkbox"; attr "data-slot" "checkbox-input" ] extra
            )
            span [ attr "data-slot" "checkbox-indicator"; attr "aria-hidden" "true" ] [ check ]
        ]

module RadioGroup =

    open Giraffe.ViewEngine
    open Classes

    let public radio_group (extra: XmlAttribute list) (children: XmlNode list) : XmlNode =
        div (
            attrs "" [ attr "data-slot" "radio-group"; attr "role" "radiogroup" ] extra
        ) children

    let public radio_group_item (extra: XmlAttribute list) : XmlNode =
        span [ attr "data-slot" "radio" ] [
            Giraffe.ViewEngine.HtmlElements.input (
                attrs "" [ _type "radio"; attr "data-slot" "radio-input" ] extra
            )
            span [ attr "data-slot" "radio-indicator"; attr "aria-hidden" "true" ] []
        ]

module Switch =

    open Giraffe.ViewEngine
    open Classes

    /// The track grows with the thumb: 16 px at sm, then 20, 24 and 28.
    [<RequireQualifiedAccess>]
    type Size =
        | Sm
        | Md
        | Lg
        | Xl

    let private size_name (size: Size) =
        match size with
        | Size.Sm -> "sm"
        | Size.Md -> "md"
        | Size.Lg -> "lg"
        | Size.Xl -> "xl"

    let public switch (size: Size) (extra: XmlAttribute list) : XmlNode =
        span [ attr "data-slot" "switch"; attr "data-size" (size_name size) ] [
            Giraffe.ViewEngine.HtmlElements.input (
                attrs "" [ _type "checkbox"; attr "role" "switch"; attr "data-slot" "switch-input" ] extra
            )
            span [ attr "data-slot" "switch-thumb" ] []
        ]

module SelectMenu =

    open System
    open Giraffe.ViewEngine
    open Thoth.Json.System.Text.Json
    open Chameleon.Common

    let public item (value: string) (label: string) : SelectMenuEntry =
        Item (value, label)

    let public group (label: string) (entries: SelectMenuEntry list) : SelectMenuEntry =
        let items =
            entries
            |> List.collect (function
                | Item (value, item_label) -> [ value, item_label ]
                | Group (_, nested) -> nested)
        Group (label, items)

    let private control
        (kind: SelectMenuKind)
        (name: string)
        (placeholder: string)
        (value: string option)
        (entries: SelectMenuEntry list)
        (icons: (string * XmlNode) list)
        (extra: XmlAttribute list)
        : XmlNode =
        let id = $"m-{Guid.NewGuid():N}"
        let spec : SelectMenuSpec = {
            Name = name
            Placeholder = placeholder
            Value = value
            Entries = entries
            Kind = kind
            Icons = [ for item_value, icon in icons -> item_value, RenderView.AsString.htmlNode icon ]
        }
        let encoded = Encode.toString 0 (Codecs.componentEncoder (Component.SelectMenu spec))
        let value_attr =
            match value with
            | Some current -> [ _value current ]
            | None -> []
        div [] [
            Giraffe.ViewEngine.HtmlElements.input (
                [ _type "hidden"; _id $"{id}-value"; _name name ]
                @ value_attr
                @ extra
            )
            div [ _id id; attr Mounts.attr_name encoded ] []
        ]

    let public select name placeholder value entries extra =
        control Select name placeholder value entries [] extra

    /// A combobox whose rows, and closed box, show an icon before the label. `icons` pairs a value with its node.
    /// Search matches the value, so icons play no part in it.
    let public combobox_with_icons name placeholder value entries icons extra =
        control Combobox name placeholder value entries icons extra

    let public combobox name placeholder value entries extra =
        control Combobox name placeholder value entries [] extra
