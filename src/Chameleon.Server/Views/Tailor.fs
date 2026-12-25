[<RequireQualifiedAccess>]
module Chameleon.Server.Views.Tailor

open System
open Giraffe.ViewEngine

open Chameleon.Common
open Chameleon.Common.Types
open Chameleon.Server.Components
open Chameleon.Server.Views.Layout

/// Prefills the job box: the sample the canned pipeline also falls back to.
let sample_job = Chameleon.Server.Core.Samples.job

let private word_count (text: string) =
    text.Split([| ' '; '\n'; '\r'; '\t' |], StringSplitOptions.RemoveEmptyEntries).Length

let parse_blocks (text: string) : DocBlock list =
    let flush_para (pending: string list) (acc: DocBlock list) =
        match pending with
        | [] -> acc
        | lines -> Para(String.concat " " (List.rev lines)) :: acc
    let rec loop (lines: string list) (pending: string list) (acc: DocBlock list) =
        match lines with
        | [] -> flush_para pending acc |> List.rev
        | line :: rest ->
            let trimmed = line.Trim()
            if trimmed = "" then
                loop rest [] (flush_para pending acc)
            elif trimmed.StartsWith("### ") then
                let body = trimmed.Substring(4)
                let left, right =
                    match body.Split('|') |> Array.map _.Trim() |> Array.toList with
                    | l :: r :: _ -> l, r
                    | l :: _ -> l, ""
                    | [] -> "", ""
                loop rest [] (Entry(left, right) :: flush_para pending acc)
            elif trimmed.StartsWith("## ") then
                loop rest [] (Section(trimmed.Substring(3)) :: flush_para pending acc)
            elif trimmed.StartsWith("# ") then
                loop rest [] (Title(trimmed.Substring(2)) :: flush_para pending acc)
            elif trimmed.StartsWith(">") then
                loop rest [] (Contact(trimmed.Substring(1).Trim()) :: flush_para pending acc)
            elif trimmed.StartsWith("- ") || trimmed.StartsWith("* ") then
                let item = trimmed.Substring(2)
                let acc = flush_para pending acc
                match acc with
                | Bullets items :: tail -> loop rest [] (Bullets(items @ [ item ]) :: tail)
                | _ -> loop rest [] (Bullets [ item ] :: acc)
            else
                loop rest (trimmed :: pending) acc
    loop (text.Replace("\r\n", "\n").Split('\n') |> Array.toList) [] []

/// A labelled switch row. An unchecked switch is not posted, so `Handlers.Tailor.parse_config` reads it as off.
let private setting_switch (name: string) (text: string) (on: bool) : XmlNode =
    div [ _class "flex items-center justify-between gap-3" ] [
        label [ attr "for" name; _class "text-sm text-foreground" ] [ encodedText text ]
        Switch.switch Switch.Size.Md [
            _id name
            _name name
            _value "yes"
            if on then attr "checked" "checked"
        ]
    ]

let private section_label (text: string) : XmlNode =
    p [ _class "text-[11px] font-medium tracking-wide text-muted-foreground uppercase" ] [
        encodedText text
    ]

let private settings_panel (config: TailorConfig) : XmlNode =
    let cover_spec = match config.Cover with Write spec -> spec | Skip -> CoverSpec.initial
    aside [ _id "tailor-settings"; _class "flex w-[22rem] shrink-0 flex-col overflow-auto border-l bg-muted/30" ] [
        div [ _class "flex items-center justify-between gap-2 px-5 py-4" ] [
            h2 [ _class "text-sm font-semibold" ] [ encodedText "Settings" ]
            Button.button Button.Ghost Button.Size.Xs [ _type "reset"; _id "settings-reset" ] [
                encodedText "Reset"
            ]
        ]
        div [ _class "flex flex-col gap-5 border-t px-5 py-6" ] [
            Alert.alert Alert.Default [ _class "mb-0" ] [
                tag "svg" [
                    attr "viewBox" "0 0 24 24"; attr "fill" "none"; attr "stroke" "currentColor"
                    attr "stroke-width" "2"; attr "stroke-linecap" "round"; attr "stroke-linejoin" "round"
                    attr "aria-hidden" "true"
                ] [
                    tag "path" [ attr "d" "M10.3 3.9L1.8 18a2 2 0 0 0 1.7 3h17a2 2 0 0 0 1.7-3L13.7 3.9a2 2 0 0 0-3.4 0z" ] []
                    tag "path" [ attr "d" "M12 9v4M12 17h.01" ] []
                ]
                Alert.alert_title [] [ encodedText "Demo" ]
                Alert.alert_description [] [
                    encodedText "AI calls are disabled for this demo, using sample data."
                ]
            ]
            div [ _class "flex flex-col gap-2" ] [
                Label.label [ attr "for" "model" ] [ encodedText "Model" ]
                SelectMenu.combobox_with_icons "model" "Select a model" (Some (Model.id config.Model)) [
                    for model in Model.all do
                        SelectMenu.item (Model.id model) (Model.id model)
                ] [
                    for model in Model.all do
                        Model.id model,
                        match Model.provider model with
                        | OpenAI -> Icons.openai
                        | Anthropic -> Icons.anthropic
                        | DeepSeek -> Icons.deepseek
                ] []
            ]
        ]
        div [ _class "flex flex-col gap-5 border-t px-5 py-6" ] [
            section_label "Documents"
            setting_switch "generate-cover" "Generate cover letter" (TailorConfig.writes_cover config)
            div [ _class "flex flex-col gap-2" ] [
                Label.label [ attr "for" "cover-length" ] [ encodedText "Cover letter length" ]
                SelectMenu.select "cover-length" "Select a length" (Some (string (CoverSpec.target_words cover_spec))) [
                    for words in CoverSpec.options do
                        SelectMenu.item (string words) $"{words} words"
                ] []
            ]
        ]
        div [ _class "flex flex-col gap-5 border-t px-5 py-6" ] [
            section_label "Pipeline"
            Segmented.control
                "humanizer-strength"
                "Humanizer strength"
                (match config.Humanizer with
                 | Light -> "light"
                 | Medium -> "medium"
                 | Strong -> "strong")
                [ { Value = "light"; Label = "Light"; Hint = "One rewrite, then one translation hop." }
                  { Value = "medium"; Label = "Medium"; Hint = "Two rewrites, then through Finnish and back." }
                  { Value = "strong"; Label = "Strong"; Hint = "Two rewrites, then Finnish, German, Korean and back." } ]
            setting_switch "humanizer-checks" "Check humanizer output" config.HumanizerChecks
            setting_switch "llm-touchup" "Cover Letter LLM touchup" config.LlmTouchup
        ]
    ]

/// Shown when the touch-up is switched on; `page script` opens it.
let private touchup_warning : XmlNode =
    tag "dialog" [
        _id "touchup-warning"
        attr "aria-labelledby" "touchup-warning-title"
        _class "m-auto w-full max-w-sm rounded-xl border bg-card p-5 text-card-foreground backdrop:bg-black/60"
    ] [
        h2 [ _id "touchup-warning-title"; _class "text-sm font-semibold" ] [ encodedText "AI touch-up is on" ]
        p [ _class "mt-2 text-sm text-muted-foreground" ] [
            encodedText "AI touch-up may improve the readability of the generated letter, but it might destroy the impact of the humanizer."
        ]
        tag "form" [ attr "method" "dialog"; _class "mt-4 flex justify-end" ] [
            Button.button Button.Default Button.Size.Sm [ _type "submit" ] [ encodedText "Got it" ]
        ]
    ]

let public form (auth: AuthInfo option) (contact: Contact) (runs: Layout.RunLink list) (job: string) : XmlNode =
    tailor_form_layout auth contact.Name runs [
        form [ _class "flex h-full min-h-0"
               attr "method" "post"
               attr "action" "/tailor" ] [
            div [ _class "mx-auto flex h-full min-h-0 w-full max-w-4xl flex-1 flex-col gap-3 p-5" ] [
                Textarea.textarea_with Quiet [
                    _name "job"
                    _id "job"
                    _class "min-h-0 flex-1 resize-none p-5 text-sm leading-relaxed"
                    attr "placeholder" "Paste the job description here…"
                    attr "autofocus" "autofocus"
                ] [ encodedText job ]
                div [ _class "flex items-center justify-between gap-3" ] [
                    span [ _id "job-words"; _class "text-sm text-muted-foreground" ] [
                        encodedText $"{word_count job} words"
                    ]
                    Button.button Button.Default Button.Size.Default [ _type "submit" ] [
                        encodedText "Generate →"
                    ]
                ]
            ]
            settings_panel TailorConfig.initial
        ]
        // Outside the form: the dialog's own close form cannot nest inside it.
        touchup_warning
        script [ _type "module"; _src "/js/app.js" ] []
        script [] [
            rawText """
(function () {
  var field = document.getElementById('job');
  var label = document.getElementById('job-words');
  if (field && label) {
    var count = function () {
      var words = field.value.trim().split(/\s+/).filter(Boolean);
      label.textContent = words.length + ' words';
    };
    field.addEventListener('input', count);
  }
  var touchup = document.getElementById('llm-touchup');
  var warning = document.getElementById('touchup-warning');
  if (touchup && warning) {
    touchup.addEventListener('change', function () { if (touchup.checked) warning.showModal(); });
  }
  // Reset is the form's native reset, meant for the settings only. It restores each field to its default,
  // so make the pasted job the textarea's default just before that happens.
  if (field) {
    field.form.addEventListener('reset', function () { field.defaultValue = field.value; });
  }
})();
"""
        ]
    ]

let public live (auth: AuthInfo option) (profile_name: string) (run: TailorRun) (documents_ready: bool) : XmlNode =
    pipeline_layout auth profile_name run.Id documents_ready [
        div [ _class "min-h-0 flex-1 p-4" ] [
            mount "h-full min-h-0" (TailorJob (run.Id, run.Config))
            script [ _type "module"; _src "/js/app.js" ] []
        ]
    ]
