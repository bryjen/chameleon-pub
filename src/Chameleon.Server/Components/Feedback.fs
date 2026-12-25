namespace Chameleon.Server.Components

module Alert =

    open Giraffe.ViewEngine
    open Classes

    type Variant =
        | Default
        | Destructive

    let private base_class =
        "relative grid w-full grid-cols-[0_1fr] items-start gap-y-0.5 rounded-lg border px-4 py-3 text-sm has-[>svg]:grid-cols-[calc(var(--spacing)*4)_1fr] has-[>svg]:gap-x-3 [&>svg]:size-4 [&>svg]:translate-y-0.5 [&>svg]:text-current"

    let private variant_class (variant: Variant) =
        match variant with
        | Default -> "bg-card text-card-foreground"
        | Destructive ->
            "bg-card text-destructive *:data-[slot=alert-description]:text-destructive/90 [&>svg]:text-current"

    let private variant_name (variant: Variant) =
        match variant with
        | Default -> "default"
        | Destructive -> "destructive"

    let public alert (variant: Variant) (extra: XmlAttribute list) (children: XmlNode list) : XmlNode =
        div (
            attrs
                (base_class + " " + variant_class variant)
                [ attr "data-slot" "alert"
                  attr "role" "alert"
                  attr "data-variant" (variant_name variant) ]
                extra
        ) children

    let public alert_title (extra: XmlAttribute list) (children: XmlNode list) : XmlNode =
        div (
            attrs
                "col-start-2 line-clamp-1 min-h-4 font-medium tracking-tight"
                [ attr "data-slot" "alert-title" ]
                extra
        ) children

    let public alert_description (extra: XmlAttribute list) (children: XmlNode list) : XmlNode =
        div (
            attrs
                "col-start-2 grid justify-items-start gap-1 text-sm text-muted-foreground [&_p]:leading-relaxed"
                [ attr "data-slot" "alert-description" ]
                extra
        ) children

module Progress =

    open Giraffe.ViewEngine
    open Classes

    let public progress (value: int) (extra: XmlAttribute list) : XmlNode =
        let clamped = max 0 (min 100 value)
        div (
            attrs
                "relative h-2 w-full overflow-hidden rounded-full bg-primary/20"
                [ attr "data-slot" "progress"
                  attr "role" "progressbar"
                  attr "aria-valuenow" (string clamped)
                  attr "aria-valuemin" "0"
                  attr "aria-valuemax" "100" ]
                extra
        ) [
            div [
                attr "data-slot" "progress-indicator"
                _class "h-full bg-primary transition-all"
                attr "style" (sprintf "width:%d%%" clamped)
            ] []
        ]

module Skeleton =

    open Giraffe.ViewEngine
    open Classes

    let public skeleton (extra: XmlAttribute list) : XmlNode =
        div (attrs "animate-pulse rounded-md bg-accent" [ attr "data-slot" "skeleton" ] extra) []
