namespace Chameleon.Client

open Feliz
open Feliz.Shadcn

/// The drawer behind the ATS panel's "View details": everything the report holds about one system.
[<RequireQualifiedAccess>]
module AtsDetails =
    open Chameleon.Common.Types

    /// The bindings' `asChild` sends null, and a slot takes one element rather than a list, so both are set by hand.
    let private as_child (element: ReactElement) =
        [ prop.custom ("asChild", true)
          prop.custom ("children", element) ]

    let private chips (label: string) (look: string) (words: string list) =
        if List.isEmpty words then
            Html.none
        else
            Html.div [
                prop.key label
                prop.className "flex flex-wrap items-center gap-1.5"
                prop.children [
                    Html.span [ prop.key "label"; prop.className "min-w-16 text-xs text-muted-foreground"; prop.text label ]
                    for word in words do
                        Html.span [ prop.key word; prop.className $"rounded-full border px-2.5 py-0.5 text-xs {look}"; prop.text word ]
                ]
            ]

    let private hit = "border-green-500/40 text-green-500"
    let private miss = "border-red-400/40 text-red-400"
    let private left_out = "border-amber-400/40 text-amber-400"

    let private paragraphs (notes: string list) =
        [ for note in notes ->
              Html.p [ prop.key note; prop.className "text-sm leading-relaxed text-muted-foreground"; prop.text note ] ]

    let private bullets (items: string list) =
        Html.ul [
            prop.key "bullets"
            prop.className "list-disc space-y-1 pl-5 text-sm leading-relaxed text-muted-foreground"
            prop.children [ for item in items -> Html.li [ prop.key item; prop.text item ] ]
        ]

    let private section (title: string) (score: int option) (body: ReactElement list) =
        Html.section [
            prop.key title
            prop.className "flex flex-col gap-2 border-b py-4 last:border-b-0"
            prop.children [
                Html.div [
                    prop.key "heading"
                    prop.className "flex items-center justify-between gap-3"
                    prop.children [
                        Html.h4 [ prop.key "title"; prop.className "text-sm font-semibold"; prop.text title ]
                        match score with
                        | Some score ->
                            Html.span [ prop.key "score"; prop.className $"text-sm tabular-nums {AtsTier.text score}"; prop.text $"{score}/100" ]
                        | None -> Html.none
                    ]
                ]
                yield! body
            ]
        ]

    let private sections (result: AtsSystemResult) = [
        section "Formatting" (Some result.Formatting.Score) (paragraphs result.Formatting.Notes)
        section "Keywords" (Some result.Keywords.Score) [
            chips "Matched:" hit result.Keywords.Matched
            chips "Dropped:" left_out result.Keywords.Dropped
            chips "Missing:" miss result.Keywords.Missing
        ]
        section "Sections" (Some result.Sections.Score) [
            chips "Present:" hit result.Sections.Present
            chips "Missing:" miss result.Sections.Missing
        ]
        section "Experience" (Some result.Experience.Score) [ bullets result.Experience.Notes ]
        section "Education" (Some result.Education.Score) [ bullets result.Education.Notes ]
        if not (List.isEmpty result.Suggestions) then
            section $"Suggestions for {AtsSystemId.name result.System}" None [ bullets result.Suggestions ]
    ]

    let private header (result: AtsSystemResult) (sample: bool) =
        Html.div [
            prop.key "header"
            prop.className "mx-auto flex w-full max-w-[720px] items-start justify-between gap-3 border-b px-5 py-4"
            prop.children [
                Html.div [
                    prop.key "names"
                    prop.className "flex flex-col gap-1"
                    prop.children [
                        Shadcn.drawerTitle [ prop.key "name"; prop.className "text-lg"; prop.text (AtsSystemId.name result.System) ]
                        Shadcn.drawerDescription [
                            prop.key "vendor"
                            prop.className "text-xs uppercase tracking-wide"
                            prop.text $"{AtsSystemId.vendor result.System} · {result.Score}/100"
                        ]
                        if sample then
                            Html.span [ prop.key "sample"; prop.className "self-start rounded-md bg-muted px-2 py-0.5 text-xs text-muted-foreground"; prop.text "Sample data" ]
                    ]
                ]
                Shadcn.drawerClose [
                    prop.key "close"
                    yield!
                        as_child (
                            Shadcn.button [
                                button.variant.outline
                                prop.type'.button
                                prop.ariaLabel "Close"
                                prop.text "✕"
                            ]
                        )
                ]
            ]
        ]

    /// The button and the drawer it opens.
    let view (result: AtsSystemResult) (sample: bool) : ReactElement =
        Shadcn.drawer [
            prop.children [
                Shadcn.drawerTrigger [
                    prop.key "trigger"
                    yield!
                        as_child (
                            Shadcn.button [
                                button.variant.outline
                                prop.type'.button
                                prop.className "w-full"
                                prop.text "View details"
                            ]
                        )
                ]
                Shadcn.drawerContent [
                    prop.key "content"
                    prop.className "data-[vaul-drawer-direction=bottom]:max-h-[85vh]"
                    prop.children [
                        header result sample
                        Html.div [
                            prop.key "body"
                            prop.className "mx-auto min-h-0 w-full max-w-[720px] flex-1 overflow-y-auto px-5 pb-6"
                            prop.children (sections result)
                        ]
                    ]
                ]
            ]
        ]
