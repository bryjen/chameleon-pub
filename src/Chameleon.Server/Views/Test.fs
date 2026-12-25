module Chameleon.Server.Views.Test

open Giraffe.Htmx.Common
open Giraffe.ViewEngine
open Giraffe.ViewEngine.Htmx
open Chameleon.Common

open Chameleon.Server.Components
open Chameleon.Server.Views.Layout

let private block (title: string) (nodes: XmlNode list) : XmlNode =
    div [ _class "flex flex-col gap-3 rounded-xl border p-6" ] [
        h2 [ _class "text-sm font-semibold" ] [ encodedText title ]
        yield! nodes
    ]

/// In-overlay HTMX target: swap replaces this node only; the island mount stays.
let public overlay_slot (slot_id: string) (path: string) (label: string) (generation: int) : XmlNode =
    let next = generation + 1
    div [ _id slot_id ] [
        p [ _class "text-sm text-muted-foreground" ] [
            encodedText $"{label} slot {generation}. Refresh fetches this fragment via HTMX."
        ]
        Button.button Button.Default Button.Size.Sm [
            _type "button"
            _hxGet $"{path}?n={next}"
            _hxTarget $"#{slot_id}"
            _hxSwap HxSwap.OuterHtml
        ] [ encodedText "Refresh" ]
    ]

let public hover_card_slot (generation: int) : XmlNode =
    overlay_slot "hover-card-slot" "/test/hover-swap" "Hover card" generation

let public dialog_slot (generation: int) : XmlNode =
    overlay_slot "dialog-slot" "/test/dialog-swap" "Dialog" generation

let public sheet_slot (generation: int) : XmlNode =
    overlay_slot "sheet-slot" "/test/sheet-swap" "Sheet" generation

/// The drawer demo: a counter htmx drives. The server keeps nothing; each button's URL carries the number it asks
/// for. A swap replaces the whole counter, so the drawer stays open and the new buttons carry the new numbers.
let public drawer_counter (count: int) : XmlNode =
    let ask_for (value: int) (variant: Button.Variant) (label: string) =
        Button.button variant Button.Size.Sm [
            _type "button"
            _hxGet $"/test/drawer-count?n={value}"
            _hxTarget "#drawer-counter"
            _hxSwap HxSwap.OuterHtml
        ] [ encodedText label ]
    div [ _id "drawer-counter"; _class "flex flex-col items-center gap-3 py-2" ] [
        p [ _class "text-4xl font-semibold tabular-nums" ] [ encodedText (string count) ]
        div [ _class "flex gap-2" ] [
            ask_for (count + 1) Button.Default "Add one"
            ask_for 0 Button.Outline "Reset"
        ]
    ]

let public page : XmlNode =
    [
        div [ _class "mx-auto flex w-full max-w-3xl flex-col gap-6 px-8 py-10" ] [
            h1 [ _class "text-2xl font-semibold" ] [ encodedText "Components" ]
            h2 [ _class "text-lg font-semibold" ] [ encodedText "Server side" ]
            block "Button" [
                div [ _class "flex flex-wrap items-center gap-2" ] [
                    Button.button Button.Default Button.Size.Default [
                        _type "button"
                        _hxPost "/test/ping"
                        _hxTarget "#ping"
                        _hxSwap HxSwap.InnerHtml
                    ] [ encodedText "Ping" ]
                    span [ _id "ping"; _class "text-sm text-muted-foreground" ] [ encodedText "Waiting." ]
                    Button.button Button.Outline Button.Size.Default [ _type "button" ] [ encodedText "Outline" ]
                    Button.button Button.Secondary Button.Size.Sm [ _type "button" ] [ encodedText "Secondary" ]
                    Button.button Button.Ghost Button.Size.Default [ _type "button" ] [ encodedText "Ghost" ]
                    Button.button Button.Destructive Button.Size.Default [ _type "button" ] [ encodedText "Destructive" ]
                    Button.button Button.Link Button.Size.Default [ _type "button" ] [ encodedText "Link" ]
                ]
            ]
            block "Badge" [
                div [ _class "flex flex-wrap items-center gap-2" ] [
                    Badge.badge Badge.Default [] [ encodedText "Default" ]
                    Badge.badge Badge.Secondary [] [ encodedText "Secondary" ]
                    Badge.badge Badge.Outline [] [ encodedText "Outline" ]
                    Badge.badge Badge.Destructive [] [ encodedText "Destructive" ]
                ]
            ]
            block "Card" [
                Card.card [ _class "max-w-md" ] [
                    Card.card_header [] [
                        Card.card_title [] [ encodedText "Problem sets" ]
                        Card.card_description [] [ encodedText "Saved sets for this transcript." ]
                        Card.card_action [] [ Badge.badge Badge.Outline [] [ encodedText "New" ] ]
                    ]
                    Card.card_content [] [ encodedText "No sets yet." ]
                    Card.card_footer [] [
                        Button.button Button.Default Button.Size.Sm [ _type "button" ] [ encodedText "Generate" ]
                    ]
                ]
            ]
            block "Alert" [
                Alert.alert Alert.Default [] [
                    Alert.alert_title [] [ encodedText "Transcript ready" ]
                    Alert.alert_description [] [ encodedText "The audio has been written out." ]
                ]
                Alert.alert Alert.Destructive [ _class "mt-3" ] [
                    Alert.alert_title [] [ encodedText "Generation failed" ]
                    Alert.alert_description [] [ encodedText "The problem set could not be stored." ]
                ]
            ]
            block "Label, input, textarea" [
                div [ _class "flex max-w-sm flex-col gap-4" ] [
                    div [ _class "flex flex-col gap-2" ] [
                        Label.label [ attr "for" "demo-name" ] [ encodedText "Name" ]
                        Input.input [ _id "demo-name"; _type "text"; attr "placeholder" "Ada" ]
                        Label.label [ attr "for" "demo-note" ] [ encodedText "Note" ]
                        Textarea.textarea [ _id "demo-note"; attr "placeholder" "A short answer" ] []
                    ]
                    Input.floating "demo-email" [ _type "email"; attr "autocomplete" "email" ] [ encodedText "Email" ] [
                        encodedText "We send the receipt here."
                    ]
                    Input.floating "demo-project" [ _type "text"; attr "value" "Website redesign" ] [
                        encodedText "Project name"
                    ] []
                ]
            ]
            block "Checkbox, radio, switch, toggle" [
                div [ _class "flex flex-col gap-6" ] [
                    Checkbox.checkbox_group [] [
                        Label.label [] [
                            Checkbox.checkbox [ _name "demo-check"; _value "yes"; attr "checked" "checked" ]
                            encodedText "Multiple correct"
                        ]
                        Label.label [] [
                            Checkbox.checkbox [ _name "demo-check"; _value "note" ]
                            encodedText "Short note"
                        ]
                    ]
                    RadioGroup.radio_group [] [
                        Label.label [] [
                            RadioGroup.radio_group_item [ _name "demo-radio"; _value "a"; attr "checked" "checked" ]
                            encodedText "Choice A"
                        ]
                        Label.label [] [
                            RadioGroup.radio_group_item [ _name "demo-radio"; _value "b" ]
                            encodedText "Choice B"
                        ]
                    ]
                    Label.label [] [
                        Switch.switch Switch.Size.Sm [ _name "demo-switch" ]
                        encodedText "Show partial transcript"
                    ]
                    div [ _class "flex gap-2" ] [
                        Toggle.toggle Toggle.Default Toggle.Size.Default [ _name "demo-toggle" ] [ encodedText "Bold" ]
                        ToggleGroup.toggle_group Toggle.Outline Toggle.Size.Default 0 [] [
                            ToggleGroup.toggle_group_item "demo-level" Toggle.Outline Toggle.Size.Default [ _value "a1" ] [
                                encodedText "A1"
                            ]
                            ToggleGroup.toggle_group_item "demo-level" Toggle.Outline Toggle.Size.Default [
                                _value "b1"
                                attr "checked" "checked"
                            ] [ encodedText "B1" ]
                            ToggleGroup.toggle_group_item "demo-level" Toggle.Outline Toggle.Size.Default [ _value "c1" ] [
                                encodedText "C1"
                            ]
                        ]
                    ]
                ]
            ]
            block "Tabs" [
                Tabs.tabs Tabs.Horizontal [] [
                    Tabs.tabs_list Tabs.Default [] [
                        Tabs.tabs_trigger "demo-tabs" "sets" true [] [ encodedText "Problem sets" ]
                        Tabs.tabs_trigger "demo-tabs" "generate" false [] [ encodedText "Generate" ]
                        Tabs.tabs_trigger "demo-tabs" "review" false [] [ encodedText "Review" ]
                        Tabs.tabs_trigger "demo-tabs" "notes" false [] [ encodedText "Notes" ]
                    ]
                    Tabs.tabs_content "demo-tabs" "sets" [ _class "text-sm" ] [
                        encodedText "Saved sets show up here. A finished set keeps its score and the questions generated from the transcript."
                    ]
                    Tabs.tabs_content "demo-tabs" "generate" [ _class "text-sm" ] [
                        encodedText "Build a set from the transcript. Pick a level, then store the questions for later."
                    ]
                    Tabs.tabs_content "demo-tabs" "review" [ _class "text-sm" ] [
                        encodedText "Wrong answers land here with a short note on what the utterance actually said."
                    ]
                    Tabs.tabs_content "demo-tabs" "notes" [ _class "text-sm" ] [
                        encodedText "Notes stay with the transcript and are not part of the score."
                    ]
                ]
                Tabs.tabs Tabs.Horizontal [] [
                    Tabs.tabs_list Tabs.Line [] [
                        Tabs.tabs_trigger "demo-line" "listen" true [] [ encodedText "Listen" ]
                        Tabs.tabs_trigger "demo-line" "read" false [] [ encodedText "Read" ]
                        Tabs.tabs_trigger "demo-line" "speak" false [] [ encodedText "Speak" ]
                    ]
                    Tabs.tabs_content "demo-line" "listen" [ _class "text-sm" ] [
                        encodedText "Play the utterance, then answer."
                    ]
                    Tabs.tabs_content "demo-line" "read" [ _class "text-sm" ] [
                        encodedText "The line of the transcript sits under this tab."
                    ]
                    Tabs.tabs_content "demo-line" "speak" [ _class "text-sm" ] [
                        encodedText "Record a reply and keep it with the set."
                    ]
                ]
            ]
            block "Accordion and collapsible" [
                Accordion.accordion [ _class "w-full max-w-md" ] [
                    Accordion.accordion_item (Some "speaker") true false [] [
                        Accordion.accordion_trigger [] [ encodedText "What does the speaker ask for?" ]
                        Accordion.accordion_content [] [
                            encodedText "A glass of water, asked for once near the start of the clip."
                        ]
                    ]
                    Accordion.accordion_item (Some "speaker") false false [] [
                        Accordion.accordion_trigger [] [ encodedText "How is it marked?" ]
                        Accordion.accordion_content [] [
                            encodedText "A wrong pick gets a short note on what the utterance actually said."
                        ]
                    ]
                    Accordion.accordion_item (Some "speaker") false true [] [
                        Accordion.accordion_trigger [] [ encodedText "Premium remarks" ]
                        Accordion.accordion_content [] [
                            encodedText "Upgrade to see the longer note."
                        ]
                    ]
                ]
                Collapsible.collapsible [ _class "mt-4 rounded-md border px-4" ] [
                    Collapsible.collapsible_trigger [] [ encodedText "Utterances" ]
                    Collapsible.collapsible_content [ _class "pb-4 text-sm text-muted-foreground" ] [
                        encodedText "The first line of the transcript."
                    ]
                ]
            ]
            block "Table" [
                Table.table [] [
                    Table.table_caption [] [ encodedText "Recent sets" ]
                    Table.table_header [] [
                        Table.table_row [] [
                            Table.table_head [] [ encodedText "Set" ]
                            Table.table_head [] [ encodedText "Score" ]
                        ]
                    ]
                    Table.table_body [] [
                        Table.table_row [] [
                            Table.table_cell [] [ encodedText "Problem set" ]
                            Table.table_cell [] [ encodedText "3 / 4" ]
                        ]
                    ]
                ]
            ]
            block "Breadcrumb and pagination" [
                Breadcrumb.breadcrumb [] [
                    Breadcrumb.breadcrumb_list [] [
                        Breadcrumb.breadcrumb_item [] [
                            Breadcrumb.breadcrumb_link [ _href "#" ] [ encodedText "Transcripts" ]
                        ]
                        Breadcrumb.breadcrumb_separator [] []
                        Breadcrumb.breadcrumb_item [] [
                            Breadcrumb.breadcrumb_page [] [ encodedText "Solve" ]
                        ]
                    ]
                ]
                Pagination.pagination [ _class "mt-4" ] [
                    Pagination.pagination_content [] [
                        Pagination.pagination_item [] [
                            Pagination.pagination_previous [ _href "#" ]
                        ]
                        Pagination.pagination_item [] [
                            Pagination.pagination_link true Button.Size.Icon [ _href "#" ] [ encodedText "1" ]
                        ]
                        Pagination.pagination_item [] [
                            Pagination.pagination_link false Button.Size.Icon [ _href "#" ] [ encodedText "2" ]
                        ]
                        Pagination.pagination_item [] [ Pagination.pagination_ellipsis [] ]
                        Pagination.pagination_item [] [
                            Pagination.pagination_next [ _href "#" ]
                        ]
                    ]
                ]
            ]
            block "Progress, separator, skeleton, avatar, aspect ratio" [
                Progress.progress 60 []
                Separator.separator Separator.Horizontal [ _class "my-2" ]
                div [ _class "flex h-8 items-center gap-3" ] [
                    span [ _class "text-sm" ] [ encodedText "Left" ]
                    Separator.separator Separator.Vertical []
                    span [ _class "text-sm" ] [ encodedText "Right" ]
                ]
                Skeleton.skeleton [ _class "h-8 w-40" ]
                Avatar.avatar_group [] [
                    Avatar.avatar Avatar.Size.Default [] [
                        Avatar.avatar_fallback [] [ encodedText "LA" ]
                    ]
                    Avatar.avatar Avatar.Size.Default [] [
                        Avatar.avatar_fallback [] [ encodedText "EN" ]
                        Avatar.avatar_badge [] []
                    ]
                    Avatar.avatar_group_count [] [ encodedText "+2" ]
                ]
                AspectRatio.aspect_ratio (16.0 / 9.0) [ _class "mt-2 max-w-sm overflow-hidden rounded-md bg-muted" ] [
                    div [ _class "flex h-full items-center justify-center text-sm text-muted-foreground" ] [
                        encodedText "16:9"
                    ]
                ]
            ]
            Separator.separator Separator.Horizontal []
            h2 [ _class "text-lg font-semibold" ] [ encodedText "Client side" ]
            block "Select" [
                SelectMenu.select "fruit" "Select a fruit" None [
                    SelectMenu.group "Fruits" [
                        SelectMenu.item "apple" "Apple"
                        SelectMenu.item "banana" "Banana"
                        SelectMenu.item "blueberry" "Blueberry"
                        SelectMenu.item "grapes" "Grapes"
                        SelectMenu.item "pineapple" "Pineapple"
                    ]
                ] []
            ]
            block "Combobox" [
                SelectMenu.combobox "framework" "Select framework..." None [
                    SelectMenu.item "next.js" "Next.js"
                    SelectMenu.item "sveltekit" "SvelteKit"
                    SelectMenu.item "nuxt.js" "Nuxt.js"
                    SelectMenu.item "remix" "Remix"
                    SelectMenu.item "astro" "Astro"
                ] []
            ]
            block "Dialog" [
                Overlay.dialog [
                    Button.button Button.Outline Button.Size.Default [ _type "button" ] [ encodedText "Edit" ]
                ] "Edit the set" [
                    dialog_slot 0
                ]
            ]
            block "Alert dialog" [
                Overlay.alert_dialog [
                    Button.button Button.Destructive Button.Size.Default [ _type "button" ] [ encodedText "Delete" ]
                ] "Delete this set?" [
                    p [ _class "text-sm text-muted-foreground" ] [ encodedText "The problems go with it." ]
                ]
            ]
            block "Sheet" [
                Overlay.sheet OverlaySide.Right [
                    Button.button Button.Outline Button.Size.Default [ _type "button" ] [ encodedText "Details" ]
                ] "Set details" [
                    sheet_slot 0
                ]
            ]
            block "Drawer" [
                Overlay.drawer OverlaySide.Bottom [
                    Button.button Button.Outline Button.Size.Default [ _type "button" ] [ encodedText "Open drawer" ]
                ] "Counter" [
                    drawer_counter 0
                ]
            ]
            block "Tooltip" [
                Overlay.tooltip [
                    Button.button Button.Ghost Button.Size.Default [ _type "button" ] [ encodedText "Save" ]
                ] [
                    encodedText "Saved locally"
                ]
            ]
            block "Hover card" [
                Overlay.hover_card [
                    Button.button Button.Outline Button.Size.Default [ _type "button" ] [ encodedText "Transcript" ]
                ] "Transcript" [
                    hover_card_slot 0
                ]
            ]
            block "Menu" [
                Overlay.menu [
                    Button.button Button.Outline Button.Size.Default [ _type "button" ] [ encodedText "Actions" ]
                ] [
                    Overlay.item "Ping" [ _hxPost "/test/ping"; _hxTarget "#ping" ]
                ]
            ]
            script [ _type "module"; _src "/js/app.js" ] []
        ]
    ]
    |> layout None
