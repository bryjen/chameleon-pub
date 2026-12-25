/// The onboarding pages, shown once after a new user's first sign-in. Standalone documents in the login
/// page's style (`Views.Auth.css`), so they do not use the app header.
///
/// Two steps: `profile` collects the details (POST /onboarding), then `demo` shows the demo notice and
/// finishes (POST /onboarding/complete).
module Chameleon.Server.Views.Onboarding

open Giraffe.ViewEngine

open Chameleon.Common.Types
open Chameleon.Server.Components

let private css = """
  .topbar { display: flex; align-items: center; gap: 24px; padding: 20px 32px; }
  .brand { display: flex; align-items: center; gap: 10px; font-weight: 600; font-size: 16px; flex-shrink: 0; }
  .brand-mark { width: 28px; height: 28px; border-radius: 8px; background: var(--primary); color: var(--primary-foreground); display: grid; place-items: center; }
  .brand-mark svg { width: 18px; height: 18px; }
  .progress { flex: 1; display: flex; align-items: center; gap: 16px; }
  .progress-track { flex: 1; height: 4px; border-radius: 999px; background: var(--muted); overflow: hidden; }
  .progress-fill { display: block; height: 100%; background: var(--primary); border-radius: 999px; transition: width 500ms ease-out; }
  @media (prefers-reduced-motion: reduce) { .progress-fill { transition: none; } }
  .step { margin: 0; font-size: 13px; color: var(--muted-foreground); white-space: nowrap; }

  main { display: flex; justify-content: center; padding: 56px 24px; }
  .wrap { width: 100%; max-width: 440px; display: flex; flex-direction: column; gap: 28px; }
  .intro { display: flex; flex-direction: column; gap: 8px; }
  h1 { margin: 0; font-size: 26px; font-weight: 600; letter-spacing: -0.01em; }
  .intro p { margin: 0; color: var(--muted-foreground); font-size: 15px; line-height: 1.6; }

  form { display: flex; flex-direction: column; gap: 18px; }
  .field { display: flex; flex-direction: column; gap: 8px; }
  label { font-size: 14px; font-weight: 500; }
  .hint { font-size: 12px; color: var(--muted-foreground); }
  .input { height: 38px; width: 100%; background: transparent; color: var(--foreground); border: 1px solid var(--input); border-radius: calc(var(--radius) - 2px); padding: 4px 12px; font-size: 14px; outline: none; box-shadow: 0 1px 2px 0 hsl(0 0% 0% / 0.05); }
  .input::placeholder { color: var(--muted-foreground); }
  .input:focus-visible { border-color: var(--ring); box-shadow: 0 0 0 3px color-mix(in oklch, var(--ring) 50%, transparent); }
  .input[readonly] { color: var(--muted-foreground); }
  .errors { margin: 0; padding: 12px 16px 12px 32px; border: 1px solid var(--destructive); border-radius: var(--radius); color: var(--destructive); font-size: 14px; line-height: 1.6; }

  .actions { margin-top: 8px; }
  .btn { display: inline-flex; align-items: center; justify-content: center; height: 38px; width: 100%; padding: 0 16px; border-radius: calc(var(--radius) - 2px); border: 1px solid transparent; font-size: 14px; font-weight: 500; cursor: pointer; }
  .btn-primary { background: var(--primary); color: var(--primary-foreground); box-shadow: 0 1px 2px 0 hsl(0 0% 0% / 0.05); }
  .btn-primary:hover { opacity: 0.9; }
  .btn:focus-visible { outline: none; box-shadow: 0 0 0 3px color-mix(in oklch, var(--ring) 50%, transparent); }

  .alert { display: grid; grid-template-columns: 16px 1fr; column-gap: 12px; align-items: start; padding: 14px 16px; border: 1px solid var(--border); border-radius: var(--radius); background: var(--card); color: var(--card-foreground); box-shadow: var(--shadow-sm); }
  .alert-icon { margin-top: 2px; }
  .alert-title { font-size: 14px; font-weight: 500; margin-bottom: 6px; }
  .alert-list { margin: 0; padding-left: 18px; font-size: 14px; line-height: 1.6; color: var(--muted-foreground); display: flex; flex-direction: column; gap: 4px; }

  @media (max-width: 600px) {
    .topbar { padding: 16px 20px; }
    main { padding: 40px 20px; }
  }
"""

let private page (title_text: string) (step: int) (content: XmlNode list) : XmlNode =
    html [ attr "lang" "en"; _class "dark" ] [
        head [] [
            meta [ attr "charset" "UTF-8" ]
            meta [ _name "viewport"; attr "content" "width=device-width, initial-scale=1.0" ]
            title [] [ encodedText title_text ]
            link [ _rel "icon"; _type "image/svg+xml"; _href "/favicon.svg" ]
            style [] [ rawText (Auth.css + css) ]
        ]
        body [] [
            header [ _class "topbar" ] [
                div [ _class "brand" ] [
                    span [ _class "brand-mark" ] [ Icons.chameleon ]
                    encodedText "Chameleon"
                ]
                div [ _class "progress" ] [
                    p [ _class "step" ] [ encodedText $"Step {step} of 2" ]
                    div [ _class "progress-track"; attr "role" "progressbar"; attr "aria-label" "Onboarding progress" ] [
                        // Starts at the previous step's width; the script below animates it to this step's width.
                        span [
                            _class "progress-fill"
                            attr "style" (if step = 1 then "width: 0%" else "width: 50%")
                            attr "data-width" (if step = 1 then "50%" else "100%")
                        ] []
                    ]
                ]
            ]
            main [] [
                div [ _class "wrap" ] content
            ]
            script [] [
                rawText "requestAnimationFrame(function(){requestAnimationFrame(function(){document.querySelectorAll('[data-width]').forEach(function(el){el.style.width=el.dataset.width;});});});"
            ]
        ]
    ]

let private hidden_token (token: string) : XmlNode =
    input [ _type "hidden"; _name "__RequestVerificationToken"; _value token ]

/// Step 1: the details form. `errors` is shown above it when the last POST did not validate.
let profile (auth: AuthInfo) (token: string) (draft: OnboardingDraft) (errors: string list) : XmlNode =
    page "Get started · Chameleon" 1 [
        div [ _class "intro" ] [
            h1 [] [ encodedText "What should we call you?" ]
            p [] [ encodedText "We'll use this to personalise your CVs and cover letters." ]
        ]
        if not errors.IsEmpty then
            ul [ _class "errors"; attr "role" "alert" ] [
                for e in errors -> li [] [ encodedText e ]
            ]
        form [ _method "post"; _action "/onboarding"; attr "novalidate" "novalidate" ] [
            hidden_token token
            div [ _class "field" ] [
                label [ _for "fullName" ] [ encodedText "Full name" ]
                input [
                    _class "input"; _id "fullName"; _name "fullName"; _type "text"
                    _value draft.FullName; attr "placeholder" "Jane Doe"; attr "autocomplete" "name"
                    attr "maxlength" "100"; attr "required" "required"
                ]
            ]
            div [ _class "field" ] [
                label [ _for "email" ] [ encodedText "Email" ]
                input [
                    _class "input"; _id "email"; _type "email"; _value auth.Email
                    attr "readonly" "readonly"; attr "autocomplete" "email"
                ]
                span [ _class "hint" ] [ encodedText "From your sign-in provider." ]
            ]
            div [ _class "field" ] [
                label [ _for "portfolio" ] [ encodedText "Portfolio website" ]
                input [
                    _class "input"; _id "portfolio"; _name "portfolio"; _type "url"
                    _value draft.Portfolio; attr "placeholder" "https://yourname.dev"; attr "autocomplete" "url"
                ]
                span [ _class "hint" ] [ encodedText "Optional" ]
            ]
            div [ _class "field" ] [
                label [ _for "linkedin" ] [ encodedText "LinkedIn profile" ]
                input [
                    _class "input"; _id "linkedin"; _name "linkedin"; _type "url"
                    _value draft.LinkedIn; attr "placeholder" "https://linkedin.com/in/yourname"; attr "autocomplete" "url"
                ]
                span [ _class "hint" ] [ encodedText "Optional" ]
            ]
            div [ _class "actions" ] [
                button [ _type "submit"; _class "btn btn-primary" ] [ encodedText "Continue" ]
            ]
        ]
    ]

/// Step 2: the demo notice, then Continue, which sets the onboarded flag.
let demo (token: string) : XmlNode =
    page "Get started · Chameleon" 2 [
        div [ _class "intro" ] [
            h1 [ _id "doneTitle"; attr "tabindex" "-1" ] [ encodedText "You're all set!" ]
            p [] [ encodedText "Your profile is ready. Here's what to expect while you explore." ]
        ]
        div [ _class "alert"; attr "role" "alert" ] [
            tag "svg" [
                _class "alert-icon"; attr "width" "16"; attr "height" "16"; attr "viewBox" "0 0 24 24"
                attr "fill" "none"; attr "stroke" "currentColor"; attr "stroke-width" "2"
                attr "stroke-linecap" "round"; attr "stroke-linejoin" "round"; attr "aria-hidden" "true"
            ] [
                tag "path" [ attr "d" "M10.3 3.9L1.8 18a2 2 0 0 0 1.7 3h17a2 2 0 0 0 1.7-3L13.7 3.9a2 2 0 0 0-3.4 0z" ] []
                tag "path" [ attr "d" "M12 9v4M12 17h.01" ] []
            ]
            div [] [
                div [ _class "alert-title" ] [ encodedText "This is only a demo" ]
                ul [ _class "alert-list" ] [
                    li [] [ encodedText "No live AI functionality. Results use canned data until we can constrain costs." ]
                    li [] [ encodedText "Sample experience and projects. Custom user data isn't part of the generation pipeline yet." ]
                    li [] [ encodedText "Review features such as ATS score prediction and AI detection don't work." ]
                    li [] [ encodedText "Accounts and saved runs are kept in memory, so they may be wiped whenever the app is redeployed or restarted." ]
                ]
            ]
        ]
        form [ _method "post"; _action "/onboarding/complete" ] [
            hidden_token token
            div [ _class "actions" ] [
                button [ _type "submit"; _class "btn btn-primary" ] [ encodedText "Continue" ]
            ]
        ]
    ]
