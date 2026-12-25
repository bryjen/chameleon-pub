namespace Chameleon.Server.Components

module Button =

    open Giraffe.ViewEngine
    open Classes

    type Variant =
        | Default
        | Destructive
        | Outline
        | Secondary
        | Ghost
        | Link

    [<RequireQualifiedAccess>]
    type Size =
        | Default
        | Xs
        | Sm
        | Lg
        | Icon
        | IconXs
        | IconSm
        | IconLg

    let private base_class =
        "inline-flex shrink-0 items-center justify-center gap-2 rounded-md text-sm font-medium whitespace-nowrap transition-all active:scale-95 outline-none focus-visible:border-ring focus-visible:ring-[3px] focus-visible:ring-ring/50 disabled:pointer-events-none disabled:opacity-50 aria-invalid:border-destructive aria-invalid:ring-destructive/20 dark:aria-invalid:ring-destructive/40 active:not-aria-[haspopup]:translate-y-px [&_svg]:pointer-events-none [&_svg]:shrink-0 [&_svg:not([class*='size-'])]:size-4"

    let private variant_class (variant: Variant) =
        match variant with
        | Default -> "bg-primary text-primary-foreground hover:bg-primary/90"
        | Destructive ->
            "bg-destructive text-white hover:bg-destructive/90 focus-visible:ring-destructive/20 dark:bg-destructive/60 dark:focus-visible:ring-destructive/40"
        | Outline ->
            "border bg-background shadow-xs hover:bg-accent hover:text-accent-foreground dark:border-input dark:bg-input/30 dark:hover:bg-input/50"
        | Secondary -> "bg-secondary text-secondary-foreground hover:bg-secondary/80"
        | Ghost -> "hover:bg-accent hover:text-accent-foreground dark:hover:bg-accent/50"
        | Link -> "text-primary underline-offset-4 hover:underline"

    let private size_class (size: Size) =
        match size with
        | Size.Default -> "h-9 px-4 py-2 has-[>svg]:px-3"
        | Size.Xs -> "h-6 gap-1 rounded-md px-2 text-xs has-[>svg]:px-1.5 [&_svg:not([class*='size-'])]:size-3"
        | Size.Sm -> "h-8 gap-1.5 rounded-md px-3 has-[>svg]:px-2.5"
        | Size.Lg -> "h-10 rounded-md px-6 has-[>svg]:px-4"
        | Size.Icon -> "size-9"
        | Size.IconXs -> "size-6 rounded-md [&_svg:not([class*='size-'])]:size-3"
        | Size.IconSm -> "size-8"
        | Size.IconLg -> "size-10"

    let private variant_name (variant: Variant) =
        match variant with
        | Default -> "default"
        | Destructive -> "destructive"
        | Outline -> "outline"
        | Secondary -> "secondary"
        | Ghost -> "ghost"
        | Link -> "link"

    let private size_name (size: Size) =
        match size with
        | Size.Default -> "default"
        | Size.Xs -> "xs"
        | Size.Sm -> "sm"
        | Size.Lg -> "lg"
        | Size.Icon -> "icon"
        | Size.IconXs -> "icon-xs"
        | Size.IconSm -> "icon-sm"
        | Size.IconLg -> "icon-lg"

    let public classes (variant: Variant) (size: Size) : string =
        String.concat " " [ base_class; variant_class variant; size_class size ]

    let public button (variant: Variant) (size: Size) (extra: XmlAttribute list) (children: XmlNode list) : XmlNode =
        Giraffe.ViewEngine.HtmlElements.button (
            attrs
                (classes variant size)
                [ attr "data-slot" "button"
                  attr "data-variant" (variant_name variant)
                  attr "data-size" (size_name size) ]
                extra
        ) children

module Toggle =

    open Giraffe.ViewEngine
    open Classes

    type Variant =
        | Default
        | Outline

    [<RequireQualifiedAccess>]
    type Size =
        | Default
        | Sm
        | Lg

    let private base_class =
        "inline-flex cursor-pointer items-center justify-center gap-2 rounded-md text-sm font-medium whitespace-nowrap transition-[color,box-shadow] outline-none hover:bg-muted hover:text-muted-foreground focus-visible:border-ring focus-visible:ring-[3px] focus-visible:ring-ring/50 disabled:pointer-events-none disabled:opacity-50 aria-invalid:border-destructive aria-invalid:ring-destructive/20 has-[:checked]:bg-accent has-[:checked]:text-accent-foreground dark:aria-invalid:ring-destructive/40 [&_svg]:pointer-events-none [&_svg]:shrink-0 [&_svg:not([class*='size-'])]:size-4"

    let private variant_class (variant: Variant) =
        match variant with
        | Default -> "bg-transparent"
        | Outline -> "border border-input bg-transparent shadow-xs hover:bg-accent hover:text-accent-foreground"

    let private size_class (size: Size) =
        match size with
        | Size.Default -> "h-9 min-w-9 px-2"
        | Size.Sm -> "h-8 min-w-8 px-1.5"
        | Size.Lg -> "h-10 min-w-10 px-2.5"

    let private variant_name (variant: Variant) =
        match variant with
        | Default -> "default"
        | Outline -> "outline"

    let private size_name (size: Size) =
        match size with
        | Size.Default -> "default"
        | Size.Sm -> "sm"
        | Size.Lg -> "lg"

    let public classes (variant: Variant) (size: Size) : string =
        String.concat " " [ base_class; variant_class variant; size_class size ]

    let public toggle (variant: Variant) (size: Size) (extra: XmlAttribute list) (children: XmlNode list) : XmlNode =
        Giraffe.ViewEngine.HtmlElements.label (
            attrs
                (classes variant size)
                [ attr "data-slot" "toggle"
                  attr "data-variant" (variant_name variant)
                  attr "data-size" (size_name size) ]
                []
        ) [
            Giraffe.ViewEngine.HtmlElements.input (attrs "sr-only" [ _type "checkbox" ] extra)
            yield! children
        ]

module ToggleGroup =

    open Giraffe.ViewEngine
    open Classes
    open Toggle

    let public toggle_group (variant: Variant) (size: Size) (spacing: int) (extra: XmlAttribute list) (children: XmlNode list) : XmlNode =
        let variant_name =
            match variant with
            | Default -> "default"
            | Outline -> "outline"
        let size_name =
            match size with
            | Size.Default -> "default"
            | Size.Sm -> "sm"
            | Size.Lg -> "lg"
        div (
            attrs
                "group/toggle-group flex w-fit items-center rounded-md data-[spacing=0]:data-[variant=outline]:shadow-xs"
                [ attr "data-slot" "toggle-group"
                  attr "data-variant" variant_name
                  attr "data-size" size_name
                  attr "data-spacing" (string spacing)
                  attr "role" "group"
                  attr "style" $"gap:{spacing}px" ]
                extra
        ) children

    let public toggle_group_item (group_name: string) (variant: Variant) (size: Size) (extra: XmlAttribute list) (children: XmlNode list) : XmlNode =
        Giraffe.ViewEngine.HtmlElements.label (
            attrs
                (classes variant size
                 + " w-auto min-w-0 shrink-0 px-3 focus:z-10 focus-visible:z-10 data-[spacing=0]:rounded-none data-[spacing=0]:shadow-none data-[spacing=0]:first:rounded-l-md data-[spacing=0]:last:rounded-r-md data-[spacing=0]:data-[variant=outline]:border-l-0 data-[spacing=0]:data-[variant=outline]:first:border-l")
                [ attr "data-slot" "toggle-group-item" ]
                []
        ) [
            Giraffe.ViewEngine.HtmlElements.input (attrs "sr-only" [ _type "radio"; _name group_name ] extra)
            yield! children
        ]
