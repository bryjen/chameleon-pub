/// The cover letter editor. The page is one client island; see `Islands/CoverEditor.fs`.
[<RequireQualifiedAccess>]
module Chameleon.Server.Views.Edit

open System
open Giraffe.ViewEngine
open Thoth.Json.System.Text.Json

open Chameleon.Common
open Chameleon.Server.Views.Layout

let public page (run_id: Guid) (text: string) : XmlNode =
    let encoded = Encode.toString 0 (Codecs.componentEncoder (CoverEditor (run_id, text)))
    editor_layout [
        div [ _id "cover-editor"; _class "flex min-h-0 flex-1 flex-col"; attr Mounts.attr_name encoded ] []
        script [ _type "module"; _src "/js/app.js" ] []
    ]
