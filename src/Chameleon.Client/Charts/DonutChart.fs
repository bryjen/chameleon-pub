namespace Chameleon.Client

open Fable.Core.JsInterop
open Feliz

/// Binding for components/donut-chart.tsx, which draws with ECharts.
[<RequireQualifiedAccess>]
module DonutChart =
    type Slice =
        { Name: string
          Color: string
          Value: float }

    /// Fills its parent. `label` describes the chart to a screen reader.
    let view (slices: Slice list) (label: string) : ReactElement =
        Feliz.Shadcn.ReactCompat.createElement (
            import "DonutChart" "@/components/donut-chart",
            createObj [
                "slices" ==>
                    [| for slice in slices ->
                        createObj [
                            "name" ==> slice.Name
                            "color" ==> slice.Color
                            "value" ==> slice.Value
                        ] |]
                "label" ==> label
            ])
