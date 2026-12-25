namespace Feliz.Shadcn

open Fable.Core
open Fable.Core.JsInterop
open Feliz

module ReactCompat =
    [<Import("createElement", "react")>]
    let createElement (comp: obj, props: obj) : ReactElement = jsNative

    [<Import("Children", "react")>]
    let private children: obj = jsNative

    let toArray (value: obj) : obj = children?toArray (value)
