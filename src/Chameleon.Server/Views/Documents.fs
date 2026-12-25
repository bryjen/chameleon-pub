/// Step 3: the finished CV and cover letter, with links to edit each stage of the letter.
[<RequireQualifiedAccess>]
module Chameleon.Server.Views.Documents

open System
open Giraffe.ViewEngine

open Chameleon.Common.Types
open Chameleon.Server.Components
open Chameleon.Server.Views.Layout

/// The letter's text stages, as they appear in URLs.
type Stage =
    | Draft
    | Humanized
    | Touchup

module Stage =
    let all = [ Draft; Humanized; Touchup ]
    let id = function
        | Draft -> "draft"
        | Humanized -> "humanized"
        | Touchup -> "touchup"
    let label = function
        | Draft -> "Draft"
        | Humanized -> "Humanized"
        | Touchup -> "Touch-up"
    let try_parse (text: string) = all |> List.tryFind (fun stage -> id stage = text)
    let text (cover: CoverDoc) = function
        | Draft -> cover.Draft
        | Humanized -> cover.Humanized
        | Touchup -> cover.Text

/// A stage without the sender lines (`> ...`): what is read, copied and edited.
let body_text (text: string) : string =
    text.Replace("\r\n", "\n").Split('\n')
    |> Array.filter (fun line -> not (line.StartsWith ">"))
    |> String.concat "\n"
    |> _.Trim()

let private word_count (text: string) =
    text.Split([| ' '; '\n'; '\r'; '\t' |], StringSplitOptions.RemoveEmptyEntries).Length

let private link_button (variant: Button.Variant) (href: string) (label: string) (extra: XmlAttribute list) =
    a ([ _href href; _class (Button.classes variant Button.Size.Sm) ] @ extra) [ encodedText label ]

/// How long ago, in the largest whole unit: `5m`, `3h`, `2d`, `4mo`, `1y`.
let private age (at: DateTimeOffset) : string =
    let span = DateTimeOffset.UtcNow - at
    if span.TotalMinutes < 1.0 then "now"
    elif span.TotalHours < 1.0 then $"{int span.TotalMinutes}m"
    elif span.TotalDays < 1.0 then $"{int span.TotalHours}h"
    elif span.TotalDays < 30.0 then $"{int span.TotalDays}d"
    elif span.TotalDays < 365.0 then $"{int (span.TotalDays / 30.0)}mo"
    else $"{int (span.TotalDays / 365.0)}y"

let private edited_badge (at: DateTimeOffset) : XmlNode =
    let exact = at.ToString("u")
    Badge.badge Badge.Variant.Default [ attr "title" $"Edited {exact}" ] [
        Icons.pencil
        encodedText $"Edited · {age at}"
    ]

/// Menu rows carry what they do as data attributes; `page_script` acts on them.
let private export_menu (run_id: Guid) (kind: string) =
    let pdf = $"/tailor/{run_id}/pdf/{kind}"
    let items =
        [ Overlay.item "Open PDF" [ attr "data-open" pdf ]
          Overlay.item "Download PDF" [ attr "data-download" pdf ] ]
#if DEBUG
    // Starts a program on the server's machine, so it is only in debug builds.
    let items = items @ [ Overlay.item "Open folder" [ attr "data-post" $"/tailor/{run_id}/open-folder" ] ]
#endif
    Overlay.menu
        [ Button.button Button.Outline Button.Size.Sm [ _type "button" ] [ encodedText "Export" ] ]
        items

let private pane (title: string) (badge: XmlNode option) (run_id: Guid) (kind: string) (selected: string) (tabs: (string * string * XmlNode) list) =
    let group = kind + "-view"
    div [ _class "flex h-full min-h-[32rem] flex-col overflow-hidden md:min-h-0" ] [
        Tabs.tabs Tabs.Horizontal [ _class "flex h-full min-h-0 flex-1 flex-col gap-0" ] [
            div [ _class "flex flex-wrap items-center justify-between gap-2 border-b px-3.5 py-2.5" ] [
                div [ _class "flex items-center gap-2" ] [
                    h2 [ _class "text-sm font-semibold" ] [ encodedText title ]
                    yield! Option.toList badge
                ]
                div [ _class "flex flex-wrap items-center gap-2" ] [
                    Tabs.tabs_list Tabs.Default [] [
                        for value, label, _ in tabs do
                            Tabs.tabs_trigger group value (value = selected) [] [ encodedText label ]
                    ]
                    export_menu run_id kind
                ]
            ]
            for value, _, content in tabs do
                Tabs.tabs_content group value [ _class "min-h-0 flex-1" ] [ content ]
        ]
    ]

let private read_only (value: string) (text: string) (edit_href: string option) =
    div [ _class "flex h-full min-h-0 flex-col" ] [
        div [ _class "min-h-0 flex-1 overflow-auto p-4" ] [
            if text = "" then
                p [ _class "text-sm text-muted-foreground" ] [ encodedText "No text saved for this stage." ]
            else
                div [ _id $"text-{value}"; _class "whitespace-pre-line text-sm leading-relaxed" ] [ encodedText text ]
        ]
        div [ _class "flex items-center gap-2 border-t px-3.5 py-2.5" ] [
            span [ _class "mr-auto text-xs text-muted-foreground" ] [ encodedText $"{word_count text} words" ]
            Button.button Button.Outline Button.Size.Sm [ _type "button"; attr "data-copy" $"text-{value}" ] [
                encodedText "Copy text"
            ]
            match edit_href with
            | Some href -> link_button Button.Default href "Edit text" []
            | None -> ()
        ]
    ]

/// The compiled PDF in the browser's viewer: the preview is the file.
let private pdf_frame (run_id: Guid) (kind: string) (title: string) =
    iframe [ _src $"/tailor/{run_id}/pdf/{kind}#view=FitH"
             _title $"{title} PDF"
             _class "block h-full w-full border-0 bg-muted" ] []

/// Posts this run's job and settings again, which starts a new run.
let private regenerate_form (run: TailorRun) =
    let hidden (name: string) (value: string) = input [ _type "hidden"; _name name; _value value ]
    form [ attr "method" "post"; attr "action" "/tailor" ] [
        textarea [ _name "job"; _class "hidden" ] [ encodedText run.JobDescription ]
        hidden "humanizer-strength" (match run.Config.Humanizer with Light -> "light" | Medium -> "medium" | Strong -> "strong")
        hidden "model" (Model.id run.Config.Model)
        if TailorConfig.writes_cover run.Config then hidden "generate-cover" "yes"
        (match run.Config.Cover with
         | Write spec -> hidden "cover-length" (string (CoverSpec.target_words spec))
         | Skip -> rawText "")
        if run.Config.HumanizerChecks then hidden "humanizer-checks" "yes"
        if run.Config.LlmTouchup then hidden "llm-touchup" "yes"
        if run.Config.Mode = Real then hidden "pipeline-live" "yes"
        Button.button Button.Outline Button.Size.Sm [ _type "submit" ] [ encodedText "Regenerate" ]
    ]

let private page_script =
    script [] [
        rawText """
(function () {
  // The chosen view lives in the URL, so a reload or the edit page comes back to it.
  document.addEventListener('change', function (event) {
    var input = event.target;
    if (input.name !== 'cv-view' && input.name !== 'cover-view') return;
    var url = new URL(location.href);
    url.searchParams.set(input.name.replace('-view', ''), input.value);
    url.searchParams.delete('saved');
    history.replaceState(null, '', url);
  });
  var download = function (href) {
    var link = document.createElement('a');
    link.href = href;
    link.download = '';
    document.body.appendChild(link);
    link.click();
    link.remove();
  };
  document.addEventListener('click', function (event) {
    var el = event.target.closest('[data-open],[data-download],[data-post],[data-copy]');
    if (!el) return;
    if (el.dataset.open) window.open(el.dataset.open, '_blank');
    if (el.dataset.download) download(el.dataset.download);
    if (el.dataset.post) fetch(el.dataset.post, { method: 'POST' });
    if (el.dataset.copy) {
      var source = document.getElementById(el.dataset.copy);
      var done = function (label) {
        el.textContent = label;
        setTimeout(function () { el.textContent = 'Copy text'; }, 1200);
      };
      navigator.clipboard.writeText(source ? source.textContent : '')
        .then(function () { done('Copied'); }, function () { done('Copy failed'); });
    }
  });
})();
"""
    ]

let public show (auth: AuthInfo option) (profile_name: string) (run: TailorRun) (docs: TailoredDocs) (job_line: string) (cv_view: string) (cover_view: string) (edited_at: DateTimeOffset option) : XmlNode =
    let cv =
        pane "CV" None run.Id "cv" cv_view [
            "text", "Raw text", read_only "cv" (docs.Cv.Text.Trim()) None
            "preview", "Preview", pdf_frame run.Id "cv" "CV"
        ]
    // The run's config wins: a letter left in the docs does not show if the run turned it off.
    let cover_doc =
        match run.Config.Cover, docs.Cover with
        | Write _, Some cover -> Some cover
        | _ -> None
    let cover =
        match cover_doc with
        | Some doc ->
            pane "Cover letter" (Option.map edited_badge edited_at) run.Id "cover" cover_view [
                for stage in Stage.all do
                    // Without a touch-up the last stage is just the final letter.
                    Stage.id stage,
                    (if stage = Touchup && not run.Config.LlmTouchup then "Final" else Stage.label stage),
                    read_only (Stage.id stage) (body_text (Stage.text doc stage)) (if stage = Touchup then Some $"/tailor/{run.Id}/edit/cover" else None)
                "preview", "Preview", pdf_frame run.Id "cover" "Cover letter"
            ]
        | None ->
            Card.card [ _class "h-full min-h-0 items-center justify-center gap-1 p-6 text-center" ] [
                p [ _class "text-sm font-medium" ] [ encodedText "No cover letter" ]
                p [ _class "text-sm text-muted-foreground" ] [ encodedText "This run has none." ]
            ]
    documents_layout auth profile_name run.Id [
        div [ _class "flex flex-wrap items-center gap-3 border-b px-4 py-2 text-sm text-muted-foreground" ] [
            span [] [ encodedText "Job" ]
            span [ _class "min-w-0 truncate text-foreground" ] [
                match cover_doc with
                | Some doc -> encodedText $"{doc.Letter.Company} · {job_line}"
                | None -> encodedText job_line
            ]
            div [ _class "ml-auto flex items-center gap-2" ] [
                link_button Button.Outline "/" "Back" []
                regenerate_form run
                a [ _href $"/tailor/{run.Id}/review"
                    _class (Button.classes Button.Default Button.Size.Sm) ] [
                    Icons.file_chart
                    encodedText "Review"
                ]
            ]
        ]
        div [ _class "grid min-h-0 flex-1 grid-cols-1 gap-0 overflow-auto md:grid-cols-2 md:overflow-hidden" ] [
            div [ _class "flex min-h-0 flex-col" ] [ cv ]
            div [ _class "flex min-h-0 flex-col md:border-l" ] [ cover ]
        ]
        page_script
        script [ _type "module"; _src "/js/app.js" ] []
    ]
