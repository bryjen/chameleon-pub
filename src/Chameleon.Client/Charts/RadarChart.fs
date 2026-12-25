namespace Chameleon.Client

open Fable.Core.JsInterop
open Feliz

/// Binding for components/radar-chart.tsx, which draws with ECharts.
[<RequireQualifiedAccess>]
module RadarChart =
    type Series =
        { Name: string
          Color: string
          /// One value out of 100 per axis.
          Values: int list }

    /// `selected` and what `on_pick` receives are series names.
    let view (axes: string list) (series: Series list) (selected: string) (on_pick: string -> unit) : ReactElement =
        Feliz.Shadcn.ReactCompat.createElement (
            import "RadarChart" "@/components/radar-chart",
            createObj [
                "axes" ==> Array.ofList axes
                "series" ==>
                    [| for one in series ->
                        createObj [
                            "name" ==> one.Name
                            "color" ==> one.Color
                            "values" ==> Array.ofList one.Values
                        ] |]
                "selected" ==> selected
                "onPick" ==> on_pick
            ])
