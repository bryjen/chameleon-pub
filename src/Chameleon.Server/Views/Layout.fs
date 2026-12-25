module Chameleon.Server.Views.Layout

open System
open Giraffe.ViewEngine
open Thoth.Json.System.Text.Json

open Chameleon.Common
open Chameleon.Common.Types
open Chameleon.Server.Components

type TailorNav =
    | JobForm
    | Generation of run_id: Guid * documents_ready: bool
    | Documents of run_id: Guid

/// An island placeholder: an empty div the client mounts the named component into.
let public mount (css_class: string) (comp: Component) : XmlNode =
    let encoded = Encode.toString 0 (Codecs.componentEncoder comp)
    div [ _id $"m-{Guid.NewGuid():N}"
          _class css_class
          attr Mounts.attr_name encoded ] []

let private brand () =
    a [ _class "inline-flex items-center gap-2 rounded-md text-lg font-semibold transition-opacity hover:opacity-70"; _href "/" ] [
        Icons.chameleon
        encodedText "Chameleon"
    ]

/// Every step in the header shares this box; the state only changes colour and the underline.
let private step_class =
    "inline-flex h-full items-center gap-1.5 whitespace-nowrap border-b-2 px-3 text-sm transition-colors"

let private step_link_hover = "hover:bg-accent/50 hover:text-foreground"

let private nav_link (href: string) (active: bool) (label: string) : XmlNode =
    let state =
        if active then "border-foreground text-foreground"
        else "border-transparent text-muted-foreground hover:border-muted-foreground/50"
    a [
        _href href
        _class $"{step_class} {step_link_hover} {state}"
        if active then attr "aria-current" "page"
    ] [ encodedText label ]

/// A step already finished: a link, ticked and in the foreground colour.
let private nav_done (href: string) (label: string) : XmlNode =
    a [ _href href
        _class $"{step_class} {step_link_hover} border-transparent text-foreground hover:border-muted-foreground/50" ] [
        span [ attr "aria-hidden" "true" ] [ encodedText "✓" ]
        encodedText label
    ]

let private nav_disabled (label: string) : XmlNode =
    span [ _class $"{step_class} cursor-not-allowed border-transparent text-muted-foreground opacity-40" ] [
        encodedText label
    ]

/// Step 3 on a run's live page: both states are rendered, and the job island swaps them when the run completes.
let private documents_step (run_id: Guid) (ready: bool) : XmlNode =
    let slot (name: string) (shown: bool) (child: XmlNode) =
        span [ attr "data-slot" name
               _class "flex h-full"
               if not shown then attr "hidden" "hidden" ] [ child ]
    span [ _class "contents" ] [
        slot "step-documents-locked" (not ready) (nav_disabled "3 · CV & cover letter")
        slot "step-documents-open" ready (nav_link $"/tailor/{run_id}/documents" false "3 · CV & cover letter")
    ]

let private run_chip (run_id: Guid) : XmlNode =
    span [
        _class "mx-1 rounded-md bg-muted px-2 py-0.5 font-mono text-xs text-muted-foreground transition-colors hover:text-foreground"
        attr "title" (string run_id)
    ] [ encodedText (run_id.ToString("N").Substring(0, 8)) ]

/// The provider's picture, or the first letter of the name in a circle when there is none.
let public avatar (info: AuthInfo) : XmlNode =
    match info.AvatarUrl with
    | Some url ->
        // no-referrer: the provider does not learn which page showed its picture
        img [
            _src url
            _alt info.FirstName
            attr "referrerpolicy" "no-referrer"
            _class "h-7 w-7 rounded-full object-cover"
        ]
    | None ->
        let initial =
            if String.IsNullOrWhiteSpace info.FirstName then "?"
            else info.FirstName.Substring(0, 1).ToUpperInvariant()
        span [ _class "flex h-7 w-7 items-center justify-center rounded-full bg-muted text-xs font-medium" ] [
            encodedText initial
        ]

/// The avatar as a dropdown: Account and Log out. A native details element, so it needs no client code.
/// A log-in link when no one is signed in.
let private user_menu (auth: AuthInfo option) : XmlNode =
    match auth with
    | None ->
        a [ _href "/login"; _class "text-sm text-muted-foreground hover:text-foreground" ] [ encodedText "Log in" ]
    | Some info ->
        let item_class = "block w-full rounded-sm px-2 py-1.5 text-left text-sm hover:bg-accent"
        let name =
            match info.ProfileUrl with
            | Some url ->
                a [ _href url; attr "target" "_blank"; attr "rel" "noopener noreferrer"; _class "text-sm font-medium hover:underline" ] [
                    encodedText info.FirstName
                ]
            | None -> span [ _class "text-sm font-medium" ] [ encodedText info.FirstName ]
        tag "details" [ _id "user-menu"; _class "relative" ] [
            tag "summary" [
                _class "flex cursor-pointer list-none items-center rounded-full [&::-webkit-details-marker]:hidden"
                attr "aria-label" "Account menu"
            ] [ avatar info ]
            div [ _class "absolute right-0 mt-2 w-56 rounded-md border bg-background p-1 shadow-md" ] [
                div [ _class "px-2 py-1.5" ] [
                    name
                    span [ _class "block truncate text-xs text-muted-foreground" ] [ encodedText info.Email ]
                ]
                div [ _class "my-1 h-px bg-border" ] []
                a [ _href "/account"; _class item_class ] [ encodedText "Account" ]
                form [ _method "post"; _action "/logout"; _class "m-0" ] [
                    button [ _type "submit"; _class item_class ] [ encodedText "Log out" ]
                ]
            ]
            // closes the menu when a click lands outside it
            script [] [ rawText "document.addEventListener('click',function(e){var m=document.getElementById('user-menu');if(m&&m.open&&!m.contains(e.target))m.open=false;});" ]
        ]

/// The "demo" badge and the instance version, shown to the left of the account menu.
let private badges () : XmlNode =
    div [ _class "flex items-center gap-2" ] [
        span [ _class "rounded-full border px-2 py-0.5 text-xs font-medium text-muted-foreground" ] [ encodedText "demo" ]
        span [ _class "rounded-full bg-muted px-2 py-0.5 text-xs font-medium text-muted-foreground" ] [
            // The version is stored with or without a leading "v"; show it with exactly one.
            encodedText ("v" + Chameleon.Server.Config.instance_version.TrimStart('v'))
        ]
    ]

/// The GitHub mark linking to the repository, with a tooltip. Sits between the badges and the account menu.
let private github_button () : XmlNode =
    Overlay.tooltip [
        a [ _href Chameleon.Server.Config.instance_repo_url
            attr "target" "_blank"
            attr "rel" "noopener noreferrer"
            attr "aria-label" "View the project on GitHub"
            _class "inline-flex items-center justify-center rounded-md p-1 text-muted-foreground hover:text-foreground" ] [
            Icons.github
        ]
    ] [
        encodedText "View the project on GitHub"
    ]

let public header (auth: AuthInfo option) : XmlNode =
    tag "header" [
        _class "fixed top-0 left-0 right-0 z-50 h-14 w-full border-b bg-background shadow-sm"
    ] [
        div [ _class "mx-auto flex h-full max-w-6xl items-center justify-between px-8" ] [
            brand ()
            div [ _class "flex items-center gap-3" ] [
                badges ()
                github_button ()
                user_menu auth
            ]
        ]
    ]

let public tailor_header (auth: AuthInfo option) (profile_name: string) (nav: TailorNav) : XmlNode =
    let job, run_id, generation, documents =
        match nav with
        | JobForm ->
            nav_link "/" true "1 · Job description",
            None,
            nav_disabled "2 · Generation",
            nav_disabled "3 · CV & cover letter"
        | Generation (run_id, documents_ready) ->
            nav_done "/" "1 · Job description",
            Some run_id,
            nav_link $"/tailor/{run_id}" true "2 · Generation",
            documents_step run_id documents_ready
        | Documents run_id ->
            nav_done "/" "1 · Job description",
            Some run_id,
            nav_done $"/tailor/{run_id}" "2 · Generation",
            nav_link $"/tailor/{run_id}/documents" true "3 · CV & cover letter"
    tag "header" [
        _class "fixed top-0 left-0 right-0 z-50 h-14 w-full border-b bg-background shadow-sm"
    ] [
        // Full width, so the brand lines up with the page under it.
        div [ _class "flex h-full items-center gap-6 px-4" ] [
            brand ()
            tag "nav" [ _class "flex h-full items-center" ] (
                [ job ]
                @ (match run_id with
                   | Some id -> [ run_chip id ]
                   | None -> [])
                @ [ generation; documents ]
            )
            div [ _class "ml-auto flex items-center gap-3" ] [
                badges ()
                github_button ()
                user_menu auth
            ]
        ]
    ]

let private document_head () =
    head [] [
        title [] [ encodedText "Chameleon" ]
        link [ _rel "icon"; _type "image/svg+xml"; _href "/favicon.svg" ]
        link [ _rel "stylesheet"; _type "text/css"; _href "/js/app.css" ]
        script [ _src "https://unpkg.com/htmx.org@2.0.4" ] []
    ]

let public main_layout (auth: AuthInfo option) (content: XmlNode list) =
    // Keep header clearance on a wrapper, not body: react-remove-scroll-bar
    // overwrites body padding when overlays lock scroll (data-scroll-locked).
    html [ _class "dark" ] [
        document_head ()
        body [] [
            header auth
            div [ _class "pt-14" ] content
        ]
    ]

/// Alias for pages that pipe content into the shared shell (sticky header + body).
let public layout (auth: AuthInfo option) (content: XmlNode list) = main_layout auth content

type RunLink = {
    Id: Guid
    Label: string
    Detail: string
    Status: string
    Href: string
    Active: bool
}

let private runs_panel (runs: RunLink list) : XmlNode =
    aside [ _class "flex w-64 shrink-0 flex-col gap-1 border-r bg-muted/40 p-3" ] [
        p [ _class "px-2 pb-1 text-xs font-medium text-muted-foreground" ] [ encodedText "Previous" ]
        RunList.run_list [
            for run in runs ->
                { Label = run.Label
                  Detail = run.Detail
                  Status = run.Status
                  Href = run.Href
                  Active = run.Active }
        ]
    ]

let private tailor_shell (auth: AuthInfo option) (profile_name: string) (nav: TailorNav) (page: XmlNode) : XmlNode =
    html [ _class "dark"; attr "style" "height:100%" ] [
        document_head ()
        body [ attr "style" "height:100%;margin:0" ] [
            tailor_header auth profile_name nav
            page
        ]
    ]

let public tailor_form_layout (auth: AuthInfo option) (profile_name: string) (runs: RunLink list) (content: XmlNode list) : XmlNode =
    let page =
        div [ _class "box-border flex h-full min-h-0 pt-14" ] [
            if not (List.isEmpty runs) then
                runs_panel runs
            div [ _class "flex min-h-0 min-w-0 flex-1 flex-col" ] content
        ]
    tailor_shell auth profile_name JobForm page

let public pipeline_layout (auth: AuthInfo option) (profile_name: string) (run_id: Guid) (documents_ready: bool) (content: XmlNode list) : XmlNode =
    let page =
        div [ _class "box-border flex h-full min-h-0 flex-col pt-14" ] content
    tailor_shell auth profile_name (Generation (run_id, documents_ready)) page

/// Full-height two-column page. The header, stylesheet, and HTMX come from the same chrome as `layout`.
let public lhs_rhs_layout (auth: AuthInfo option) (lhs: XmlNode list) (rhs: XmlNode list) : XmlNode =
    html [ _class "dark"; attr "style" "height:100%" ] [
        document_head ()
        body [ attr "style" "height:100%;margin:0" ] [
            header auth
            div [ attr "style" "box-sizing:border-box;height:100%;display:grid;grid-template-columns:1fr 1fr;gap:1.5rem;padding:2rem;padding-top:calc(3.5rem + 2rem)" ] [
                div [ attr "style" "min-height:0;display:flex;flex-direction:column;gap:1.5rem" ] lhs
                div [ _class "rounded-xl border p-6"; attr "style" "min-height:0;overflow:auto" ] rhs
            ]
        ]
    ]

/// Step 3 and its edit page: the shared header over a full-height column.
let public documents_layout (auth: AuthInfo option) (profile_name: string) (run_id: Guid) (content: XmlNode list) : XmlNode =
    tailor_shell auth profile_name (Documents run_id) (div [ _class "box-border flex h-full min-h-0 flex-col pt-14" ] content)

/// The editor has its own toolbar in place of the shared header.
let public editor_layout (content: XmlNode list) : XmlNode =
    html [ _class "dark"; attr "style" "height:100%" ] [
        document_head ()
        body [ _class "flex h-full flex-col overflow-hidden"; attr "style" "margin:0" ] content
    ]
