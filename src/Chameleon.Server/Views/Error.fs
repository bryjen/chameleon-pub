/// Error pages. `not_found` has no shared header: theme text and Button over a dithered WebGL background
/// (`WebRoot/not-found.js`, plain script, not part of the client build).
module Chameleon.Server.Views.Error

open System
open Giraffe.ViewEngine

open Chameleon.Server.Components

let private default_message =
    "The page you're looking for doesn't exist or has moved. Check the address, or head back to the start."

/// Heavy black halos keep the text and button readable over the bright parts of the background.
let private text_halo = "[text-shadow:0_0_6px_#000,0_0_16px_#000,0_2px_24px_#000]"

let private button_halo =
    "shadow-[0_0_0_2px_#000,0_4px_18px_rgba(0,0,0,0.9),0_0_28px_rgba(0,0,0,0.8)]"

/// A blank `msg` shows the general explanation.
let public not_found (msg: string) : XmlNode =
    html [ attr "lang" "en"; _class "dark" ] [
        head [] [
            meta [ attr "charset" "UTF-8" ]
            meta [ _name "viewport"; attr "content" "width=device-width, initial-scale=1.0" ]
            title [] [ encodedText "404 - Page not found" ]
            link [ _rel "icon"; _type "image/svg+xml"; _href "/favicon.svg" ]
            link [ _rel "stylesheet"; _type "text/css"; _href "/js/app.css" ]
        ]
        // Black, not the theme background: the dither is drawn on black.
        body [ _class "m-0 h-dvh overflow-hidden !bg-black text-foreground" ] [
            canvas [ _id "bg"; attr "aria-hidden" "true"; _class "fixed inset-0 block h-full w-full" ] []
            main [ _class "pointer-events-none relative z-10 flex h-full flex-col items-center justify-center p-6 text-center" ] [
                div [ _class $"flex max-w-md flex-col items-center {text_halo}" ] [
                    h1 [ _class "text-8xl leading-none font-semibold tracking-tight" ] [ encodedText "404" ]
                    h2 [ _class "mt-2 text-xl font-semibold" ] [ encodedText "Page not found" ]
                    p [ _class "mt-3 mb-6 text-sm leading-relaxed font-medium text-foreground/85" ] [
                        encodedText (if String.IsNullOrWhiteSpace msg then default_message else msg)
                    ]
                    a [ _href "/"
                        _class $"{Button.classes Button.Default Button.Size.Lg} pointer-events-auto [text-shadow:none] {button_halo}" ] [
                        encodedText "Back to home"
                    ]
                ]
            ]
            script [ _src "/not-found.js" ] []
        ]
    ]
