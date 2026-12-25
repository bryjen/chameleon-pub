/// The login page: a standalone document with a dithered panel on the right (`WebRoot/login-dither.js`).
/// Like the 404 page, it does not use the shared header or the app stylesheet.
module Chameleon.Server.Views.Auth

open Giraffe.ViewEngine

open Chameleon.Server.Components

let css = """
  @import url("https://fonts.googleapis.com/css2?family=Inter:wght@400;500;600;700&display=swap");
  :root {
    --font-sans: "Inter", sans-serif;
    --background: oklch(0.1913 0 0);
    --foreground: oklch(0.9173 0.0133 82.4015);
    --card: oklch(0.2264 0 0);
    --card-foreground: oklch(0.9173 0.0133 82.4015);
    --primary: oklch(0.8520 0.0205 100.6306);
    --primary-foreground: oklch(0.3329 0 0);
    --muted-foreground: oklch(0.6348 0.0113 81.7875);
    --accent: oklch(0.3329 0 0);
    --destructive: oklch(0.6368 0.2078 25.3313);
    --border: oklch(0.2931 0 0);
    --input: oklch(0.2931 0 0);
    --ring: oklch(0.8520 0.0205 100.6306);
    --radius: 0.5rem;
    --shadow-sm: 0px 6px 15px 0px hsl(0 0% 0% / 0.30), 0px 1px 2px -1px hsl(0 0% 0% / 0.30);
    --shadow-lg: 0px 6px 15px 0px hsl(0 0% 0% / 0.30), 0px 4px 6px -1px hsl(0 0% 0% / 0.30);
  }
  * { box-sizing: border-box; border-color: var(--border); }
  html, body { margin: 0; min-height: 100%; background: var(--background); color: var(--foreground); font-family: var(--font-sans); font-size: 14px; letter-spacing: 0.01em; -webkit-font-smoothing: antialiased; }

  .page { min-height: 100vh; display: grid; grid-template-columns: 1fr 1fr; }

  /* Left: login */
  .auth { display: flex; align-items: center; justify-content: center; padding: 32px 24px; }
  .auth-inner { width: 100%; max-width: 380px; display: flex; flex-direction: column; align-items: center; text-align: center; }
  .brand { margin-bottom: 24px; }
  .brand-mark { width: 52px; height: 52px; border-radius: 14px; background: var(--primary); color: var(--primary-foreground); display: grid; place-items: center; }
  .brand-mark svg { width: 28px; height: 28px; }

  .card { color: var(--card-foreground); display: flex; flex-direction: column; gap: 24px; width: 100%; }
  .card-header { display: flex; flex-direction: column; align-items: center; text-align: center; gap: 6px; }
  .card-title { margin: 0; font-size: 24px; font-weight: 600; letter-spacing: -0.01em; }
  .card-content { display: flex; flex-direction: column; gap: 12px; }

  .btn { display: inline-flex; align-items: center; justify-content: center; gap: 8px; height: 44px; width: 100%; padding: 0 16px; border-radius: 999px; border: 1px solid transparent; font-size: 14px; font-weight: 500; cursor: pointer; text-decoration: none; transition: background-color 150ms ease; white-space: nowrap; }
  .btn-outline { background: var(--background); color: var(--foreground); border-color: var(--input); box-shadow: 0 1px 2px 0 hsl(0 0% 0% / 0.05); }
  .btn-outline:hover { background: var(--accent); }
  .btn svg { width: 18px; height: 18px; flex-shrink: 0; }
  /* Set when a provider button is clicked: the provider's page can take a while to open. */
  .spinner { display: none; width: 14px; height: 14px; border-radius: 50%; border: 2px solid currentColor; border-right-color: transparent; animation: spin 0.8s linear infinite; }
  .btn.loading { opacity: 0.6; pointer-events: none; }
  .btn.loading svg { display: none; }
  .btn.loading .spinner { display: inline-block; }
  @keyframes spin { to { transform: rotate(360deg); } }
  .btn:focus-visible { outline: none; box-shadow: 0 0 0 3px color-mix(in oklch, var(--ring) 50%, transparent); }

  .legal { margin: 16px 0 0; font-size: 13px; line-height: 1.5; color: var(--muted-foreground); text-align: center; max-width: 320px; }

  /* Right: dither */
  .visual { position: relative; overflow: hidden; border-left: 1px solid var(--border); background: #080808; container-type: size; }
  .visual canvas { position: absolute; inset: 0; width: 100%; height: 100%; display: block; }

  /* Demo card, centred over the dither. Shown only when the panel has room. */
  .promo { display: none; position: absolute; inset: 0; margin: auto; z-index: 1; width: min(440px, calc(100% - 48px)); height: fit-content; flex-direction: column; gap: 12px; padding: 14px; background: var(--card); color: var(--card-foreground); border: 1px solid var(--border); border-radius: 12px; box-shadow: var(--shadow-lg); }
  .promo-top { display: flex; align-items: center; justify-content: space-between; font-size: 13px; color: var(--muted-foreground); }
  .promo-top a { display: inline-flex; align-items: center; gap: 6px; color: var(--foreground); text-decoration: none; }
  .promo-top a:hover { text-decoration: underline; text-underline-offset: 4px; }
  .promo-media { position: relative; aspect-ratio: 16 / 9; border-radius: 8px; overflow: hidden; background: #000; }
  .promo-media video { width: 100%; height: 100%; display: block; object-fit: cover; }
  .promo-points { display: flex; flex-direction: column; gap: 12px; }
  .promo-point { display: flex; flex-direction: column; gap: 2px; }
  .promo-point strong { font-size: 14px; font-weight: 600; color: var(--foreground); }
  .promo-point span { font-size: 13px; line-height: 1.5; color: var(--muted-foreground); }
  @container (min-width: 520px) and (min-height: 460px) { .promo { display: flex; } }

  @media (max-width: 900px) {
    .page { grid-template-columns: 1fr; }
    .visual { display: none; }
  }
  @media (prefers-reduced-motion: reduce) { * { scroll-behavior: auto; } }
"""

/// The Google "G" in its four brand colours.
let private google_icon : XmlNode =
    tag "svg" [ attr "viewBox" "0 0 18 18"; attr "aria-hidden" "true" ] [
        tag "path" [ attr "fill" "#4285F4"; attr "d" "M17.64 9.2045c0-.6381-.0573-1.2518-.1636-1.8409H9v3.4814h4.8436c-.2086 1.125-.8427 2.0782-1.7959 2.7164v2.2581h2.9087c1.7018-1.5668 2.6836-3.874 2.6836-6.615z" ] []
        tag "path" [ attr "fill" "#34A853"; attr "d" "M9 18c2.43 0 4.4673-.8064 5.9564-2.1805l-2.9087-2.2581c-.8064.54-1.8377.8591-3.0477.8591-2.3441 0-4.3282-1.5832-5.0359-3.7105H.9574v2.3318C2.4382 15.9832 5.4818 18 9 18z" ] []
        tag "path" [ attr "fill" "#FBBC05"; attr "d" "M3.9641 10.71c-.18-.54-.2823-1.1168-.2823-1.71s.1023-1.17.2823-1.71V4.9582H.9573A8.9996 8.9996 0 0 0 0 9c0 1.4523.3477 2.8268.9573 4.0418L3.9641 10.71z" ] []
        tag "path" [ attr "fill" "#EA4335"; attr "d" "M9 3.5795c1.3214 0 2.5077.4541 3.4405 1.346l2.5813-2.5814C13.4632.8918 11.426 0 9 0 5.4818 0 2.4382 2.0168.9573 4.9582L3.9641 7.29C4.6718 5.1627 6.6559 3.5795 9 3.5795z" ] []
    ]

let private promo_point (title: string) (detail: string) : XmlNode =
    div [ _class "promo-point" ] [
        strong [] [ encodedText title ]
        span [] [ encodedText detail ]
    ]

/// On click the button shows a spinner and says where it is going. The link still navigates; the state is
/// cleared when the page is restored from the back-forward cache, so a Back press does not leave it stuck.
let private loading_script =
    "document.querySelectorAll('[data-provider]').forEach(function(a){" +
    "a.addEventListener('click',function(){" +
    "a.classList.add('loading');a.setAttribute('aria-disabled','true');" +
    "var l=a.querySelector('[data-label]');if(l)l.textContent='Redirecting\u2026';});});" +
    "window.addEventListener('pageshow',function(e){if(!e.persisted)return;" +
    "document.querySelectorAll('[data-provider]').forEach(function(a){" +
    "a.classList.remove('loading');a.removeAttribute('aria-disabled');" +
    "var l=a.querySelector('[data-label]');if(l)l.textContent=a.dataset.provider==='google'?'Continue with Google':'Continue with GitHub';});});"

let login : XmlNode =
    html [ attr "lang" "en"; _class "dark" ] [
        head [] [
            meta [ attr "charset" "UTF-8" ]
            meta [ _name "viewport"; attr "content" "width=device-width, initial-scale=1.0" ]
            title [] [ encodedText "Log in" ]
            link [ _rel "icon"; _type "image/svg+xml"; _href "/favicon.svg" ]
            style [] [ rawText css ]
        ]
        body [] [
            div [ _class "page" ] [
                section [ _class "auth"; attr "aria-label" "Log in" ] [
                    div [ _class "auth-inner" ] [
                        div [ _class "brand" ] [
                            span [ _class "brand-mark" ] [ Icons.chameleon ]
                        ]
                        div [ _class "card" ] [
                            div [ _class "card-header" ] [
                                h1 [ _class "card-title" ] [ encodedText "Login/Register to Chameleon" ]
                            ]
                            div [ _class "card-content" ] [
                                a [ _href "/login/google"; _class "btn btn-outline"; attr "data-provider" "google" ] [
                                    google_icon
                                    span [ _class "spinner"; attr "aria-hidden" "true" ] []
                                    span [ attr "data-label" "" ] [ encodedText "Continue with Google" ]
                                ]
                                a [ _href "/login/github"; _class "btn btn-outline"; attr "data-provider" "github" ] [
                                    Icons.github
                                    span [ _class "spinner"; attr "aria-hidden" "true" ] []
                                    span [ attr "data-label" "" ] [ encodedText "Continue with GitHub" ]
                                ]
                            ]
                        ]
                        p [ _class "legal" ] [
                            encodedText "By continuing, you agree to Chameleon's Terms and Privacy Policy."
                        ]
                    ]
                ]
                section [ _id "visual"; _class "visual" ] [
                    canvas [ _id "bg"; attr "aria-hidden" "true" ] []
                    div [ _class "promo" ] [
                        div [ _class "promo-top" ] [
                            span [] [ encodedText "See the demo in action" ]
                            a [
                                _href "https://ipkmtqblwsgrzdevpvvl.supabase.co/storage/v1/object/public/personal/chameleon_demo_1.mp4"
                                attr "target" "_blank"
                                attr "rel" "noopener"
                            ] [ encodedText "demo" ]
                        ]
                        div [ _class "promo-media" ] [
                            video [
                                _src "https://ipkmtqblwsgrzdevpvvl.supabase.co/storage/v1/object/public/personal/chameleon_demo_1.mp4"
                                attr "autoplay" "autoplay"
                                attr "muted" "muted"
                                attr "loop" "loop"
                                attr "playsinline" "playsinline"
                                attr "controls" "controls"
                                attr "preload" "metadata"
                            ] []
                        ]
                        div [ _class "promo-points" ] [
                            promo_point "Tailored to every posting" "Your CV and cover letter are rewritten for the job you're applying to."
                            promo_point "Ready to send in minutes" "Generates a clean PDF you can attach to any application."
                            promo_point "Every application in one place" "Track what you sent, where, and what happened next."
                        ]
                    ]
                ]
            ]
            script [ _src "/login-dither.js" ] []
            script [] [ rawText loading_script ]
        ]
    ]
