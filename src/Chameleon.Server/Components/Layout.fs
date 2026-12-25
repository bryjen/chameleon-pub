namespace Chameleon.Server.Components

module Classes =

    open Giraffe.ViewEngine

    let private class_value (attribute: XmlAttribute) : string option =
        match attribute with
        | KeyValue (key, value) when key = "class" -> Some value
        | _ -> None

    /// Component classes plus a caller <c>class</c>, as one attribute. Other attributes pass through.
    let public attrs (base_class: string) (own: XmlAttribute list) (extra: XmlAttribute list) : XmlAttribute list =
        let added =
            extra
            |> List.choose class_value
            |> String.concat " "
        let classes = (base_class + " " + added).Trim()
        let rest = extra |> List.filter (class_value >> Option.isNone)
        own @ [ _class classes ] @ rest

module Separator =

    open Giraffe.ViewEngine
    open Classes

    type Orientation =
        | Horizontal
        | Vertical

    let private base_class =
        "shrink-0 bg-border data-[orientation=horizontal]:h-px data-[orientation=horizontal]:w-full data-[orientation=vertical]:h-full data-[orientation=vertical]:w-px"

    let private orientation_name (orientation: Orientation) =
        match orientation with
        | Horizontal -> "horizontal"
        | Vertical -> "vertical"

    let public separator (orientation: Orientation) (extra: XmlAttribute list) : XmlNode =
        div (
            attrs
                base_class
                [ attr "data-slot" "separator"
                  attr "data-orientation" (orientation_name orientation)
                  attr "role" "separator" ]
                extra
        ) []

module AspectRatio =

    open Giraffe.ViewEngine
    open Classes

    let public aspect_ratio (ratio: float) (extra: XmlAttribute list) (children: XmlNode list) : XmlNode =
        div (
            attrs
                ""
                [ attr "data-slot" "aspect-ratio"
                  attr "style" $"aspect-ratio:{ratio}" ]
                extra
        ) children
