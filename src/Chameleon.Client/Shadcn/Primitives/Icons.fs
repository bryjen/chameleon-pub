namespace Feliz.Shadcn

open Fable.Core
open Fable.Core.JsInterop
open Feliz

[<Erase>]
type Lucide =
    static member inline Check (props: list<ISvgAttribute>) =
        ReactCompat.createElement (import "Check" "lucide-react", createObj !!props)

    static member inline ChevronsUpDown (props: list<ISvgAttribute>) =
        ReactCompat.createElement (import "ChevronsUpDown" "lucide-react", createObj !!props)
