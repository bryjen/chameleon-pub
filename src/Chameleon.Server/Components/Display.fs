namespace Chameleon.Server.Components

module Avatar =

    open Giraffe.ViewEngine
    open Classes

    [<RequireQualifiedAccess>]
    type Size =
        | Default
        | Sm
        | Lg

    let private size_name (size: Size) =
        match size with
        | Size.Default -> "default"
        | Size.Sm -> "sm"
        | Size.Lg -> "lg"

    let private root_class =
        "group/avatar relative flex size-8 shrink-0 overflow-hidden rounded-full select-none data-[size=lg]:size-10 data-[size=sm]:size-6"

    let public avatar (size: Size) (extra: XmlAttribute list) (children: XmlNode list) : XmlNode =
        div (
            attrs
                root_class
                [ attr "data-slot" "avatar"
                  attr "data-size" (size_name size) ]
                extra
        ) children

    let public avatar_image (extra: XmlAttribute list) : XmlNode =
        img (attrs "aspect-square size-full" [ attr "data-slot" "avatar-image" ] extra)

    let public avatar_fallback (extra: XmlAttribute list) (children: XmlNode list) : XmlNode =
        span (
            attrs
                "flex size-full items-center justify-center rounded-full bg-muted text-sm text-muted-foreground group-data-[size=sm]/avatar:text-xs"
                [ attr "data-slot" "avatar-fallback" ]
                extra
        ) children

    let public avatar_badge (extra: XmlAttribute list) (children: XmlNode list) : XmlNode =
        span (
            attrs
                "absolute right-0 bottom-0 z-10 inline-flex items-center justify-center rounded-full bg-primary text-primary-foreground ring-2 ring-background select-none group-data-[size=sm]/avatar:size-2 group-data-[size=sm]/avatar:[&>svg]:hidden group-data-[size=default]/avatar:size-2.5 group-data-[size=default]/avatar:[&>svg]:size-2 group-data-[size=lg]/avatar:size-3 group-data-[size=lg]/avatar:[&>svg]:size-2"
                [ attr "data-slot" "avatar-badge" ]
                extra
        ) children

    let public avatar_group (extra: XmlAttribute list) (children: XmlNode list) : XmlNode =
        div (
            attrs
                "group/avatar-group flex -space-x-2 *:data-[slot=avatar]:ring-2 *:data-[slot=avatar]:ring-background"
                [ attr "data-slot" "avatar-group" ]
                extra
        ) children

    let public avatar_group_count (extra: XmlAttribute list) (children: XmlNode list) : XmlNode =
        div (
            attrs
                "relative flex size-8 shrink-0 items-center justify-center rounded-full bg-muted text-sm text-muted-foreground ring-2 ring-background group-has-data-[size=lg]/avatar-group:size-10 group-has-data-[size=sm]/avatar-group:size-6 [&>svg]:size-4 group-has-data-[size=lg]/avatar-group:[&>svg]:size-5 group-has-data-[size=sm]/avatar-group:[&>svg]:size-3"
                [ attr "data-slot" "avatar-group-count" ]
                extra
        ) children

module Badge =

    open Giraffe.ViewEngine
    open Classes

    type Variant =
        | Default
        | Secondary
        | Destructive
        | Outline
        | Ghost
        | Link

    let private base_class =
        "inline-flex w-fit shrink-0 items-center justify-center gap-1 overflow-hidden rounded-full border border-transparent px-2 py-0.5 text-xs font-medium whitespace-nowrap transition-[color,box-shadow] focus-visible:border-ring focus-visible:ring-[3px] focus-visible:ring-ring/50 aria-invalid:border-destructive aria-invalid:ring-destructive/20 dark:aria-invalid:ring-destructive/40 [&>svg]:pointer-events-none [&>svg]:size-3"

    let private variant_class (variant: Variant) =
        match variant with
        | Default -> "bg-primary text-primary-foreground [a&]:hover:bg-primary/90"
        | Secondary -> "bg-secondary text-secondary-foreground [a&]:hover:bg-secondary/90"
        | Destructive ->
            "bg-destructive text-white focus-visible:ring-destructive/20 dark:bg-destructive/60 dark:focus-visible:ring-destructive/40 [a&]:hover:bg-destructive/90"
        | Outline -> "border-border text-foreground [a&]:hover:bg-accent [a&]:hover:text-accent-foreground"
        | Ghost -> "[a&]:hover:bg-accent [a&]:hover:text-accent-foreground"
        | Link -> "text-primary underline-offset-4 [a&]:hover:underline"

    let private variant_name (variant: Variant) =
        match variant with
        | Default -> "default"
        | Secondary -> "secondary"
        | Destructive -> "destructive"
        | Outline -> "outline"
        | Ghost -> "ghost"
        | Link -> "link"

    let public badge (variant: Variant) (extra: XmlAttribute list) (children: XmlNode list) : XmlNode =
        span (
            attrs
                (base_class + " " + variant_class variant)
                [ attr "data-slot" "badge"
                  attr "data-variant" (variant_name variant) ]
                extra
        ) children

module Card =

    open Giraffe.ViewEngine
    open Classes

    let public card (extra: XmlAttribute list) (children: XmlNode list) : XmlNode =
        div (
            attrs
                "flex flex-col gap-6 rounded-xl border bg-card py-6 text-card-foreground shadow-sm"
                [ attr "data-slot" "card" ]
                extra
        ) children

    let public card_header (extra: XmlAttribute list) (children: XmlNode list) : XmlNode =
        div (
            attrs
                "@container/card-header grid auto-rows-min grid-rows-[auto_auto] items-start gap-2 px-6 has-data-[slot=card-action]:grid-cols-[1fr_auto] [.border-b]:pb-6"
                [ attr "data-slot" "card-header" ]
                extra
        ) children

    let public card_title (extra: XmlAttribute list) (children: XmlNode list) : XmlNode =
        div (attrs "leading-none font-semibold" [ attr "data-slot" "card-title" ] extra) children

    let public card_description (extra: XmlAttribute list) (children: XmlNode list) : XmlNode =
        div (attrs "text-sm text-muted-foreground" [ attr "data-slot" "card-description" ] extra) children

    let public card_action (extra: XmlAttribute list) (children: XmlNode list) : XmlNode =
        div (
            attrs
                "col-start-2 row-span-2 row-start-1 self-start justify-self-end"
                [ attr "data-slot" "card-action" ]
                extra
        ) children

    let public card_content (extra: XmlAttribute list) (children: XmlNode list) : XmlNode =
        div (attrs "px-6" [ attr "data-slot" "card-content" ] extra) children

    let public card_footer (extra: XmlAttribute list) (children: XmlNode list) : XmlNode =
        div (attrs "flex items-center px-6 [.border-t]:pt-6" [ attr "data-slot" "card-footer" ] extra) children

module Table =

    open Giraffe.ViewEngine
    open Classes

    let public table (extra: XmlAttribute list) (children: XmlNode list) : XmlNode =
        div [ attr "data-slot" "table-container"; _class "relative w-full overflow-x-auto" ] [
            Giraffe.ViewEngine.HtmlElements.table
                (attrs "w-full caption-bottom text-sm" [ attr "data-slot" "table" ] extra)
                children
        ]

    let public table_header (extra: XmlAttribute list) (children: XmlNode list) : XmlNode =
        thead (attrs "[&_tr]:border-b" [ attr "data-slot" "table-header" ] extra) children

    let public table_body (extra: XmlAttribute list) (children: XmlNode list) : XmlNode =
        tbody (attrs "[&_tr:last-child]:border-0" [ attr "data-slot" "table-body" ] extra) children

    let public table_footer (extra: XmlAttribute list) (children: XmlNode list) : XmlNode =
        tfoot (
            attrs
                "border-t bg-muted/50 font-medium [&>tr]:last:border-b-0"
                [ attr "data-slot" "table-footer" ]
                extra
        ) children

    let public table_row (extra: XmlAttribute list) (children: XmlNode list) : XmlNode =
        tr (
            attrs
                "border-b transition-colors hover:bg-muted/50 has-aria-expanded:bg-muted/50 data-[state=selected]:bg-muted"
                [ attr "data-slot" "table-row" ]
                extra
        ) children

    let public table_head (extra: XmlAttribute list) (children: XmlNode list) : XmlNode =
        th (
            attrs
                "h-10 px-2 text-left align-middle font-medium whitespace-nowrap text-foreground [&:has([role=checkbox])]:pr-0 [&>[role=checkbox]]:translate-y-[2px]"
                [ attr "data-slot" "table-head" ]
                extra
        ) children

    let public table_cell (extra: XmlAttribute list) (children: XmlNode list) : XmlNode =
        td (
            attrs
                "p-2 align-middle whitespace-nowrap [&:has([role=checkbox])]:pr-0 [&>[role=checkbox]]:translate-y-[2px]"
                [ attr "data-slot" "table-cell" ]
                extra
        ) children

    let public table_caption (extra: XmlAttribute list) (children: XmlNode list) : XmlNode =
        caption (attrs "mt-4 text-sm text-muted-foreground" [ attr "data-slot" "table-caption" ] extra) children
