/// The signed-in user's account details. Read only for now.
module Chameleon.Server.Views.Account

open Giraffe.ViewEngine

open Chameleon.Common.Types
open Chameleon.Server.Views.Layout

let private row (label: string) (value: XmlNode) : XmlNode =
    div [ _class "flex flex-col gap-1 border-b py-3 sm:flex-row sm:items-center sm:justify-between" ] [
        dt [ _class "text-sm text-muted-foreground" ] [ encodedText label ]
        dd [ _class "text-sm font-medium" ] [ value ]
    ]

let private provider_name (provider: AuthProvider) : string =
    match provider with
    | Google -> "Google"
    | Github -> "GitHub"

let page (auth: AuthInfo) : XmlNode =
    let profile =
        match auth.ProfileUrl with
        | Some url -> a [ _href url; attr "target" "_blank"; attr "rel" "noopener noreferrer"; _class "underline" ] [ encodedText url ]
        | None -> encodedText "Not shared by the provider"
    [
        div [ _class "mx-auto flex max-w-xl flex-col gap-6 p-8" ] [
            h1 [ _class "text-2xl font-semibold" ] [ encodedText "Account" ]
            div [ _class "flex items-center gap-4" ] [
                // the header avatar is 28px; this one is larger
                img [
                    _src (defaultArg auth.AvatarUrl "")
                    _alt auth.FirstName
                    attr "referrerpolicy" "no-referrer"
                    _class "h-16 w-16 rounded-full object-cover"
                ]
                span [ _class "text-lg font-medium" ] [ encodedText auth.FirstName ]
            ]
            dl [ _class "flex flex-col" ] [
                row "Name" (encodedText auth.FirstName)
                row "Email" (encodedText auth.Email)
                row "Signed in with" (encodedText (provider_name auth.Provider))
                row "Profile" profile
            ]
            a [ _href "/"; _class "text-sm text-muted-foreground hover:text-foreground" ] [ encodedText "Back to Chameleon" ]
        ]
    ] |> layout (Some auth)
