import { useEffect } from "react"
import * as echarts from "echarts/core"
import { PieChart } from "echarts/charts"

import { useChart } from "./use-chart"

echarts.use([PieChart])

type Slice = {
    name: string
    color: string
    value: number
}

type Props = {
    slices: Slice[]
    /** What a screen reader says in place of the drawing. */
    label: string
}

/** A ring split by the slices' values, clockwise from the top. It fills its parent, which may lay text over the hole. */
export function DonutChart({ slices, label }: Props) {
    const { host, chart } = useChart()
    // The caller builds a new array on every render, so the option is set again only when the contents change.
    const contents = JSON.stringify(slices)

    useEffect(() => {
        chart.current!.setOption({
            series: [{
                type: "pie",
                // Percentages of half the box.
                radius: ["63%", "83%"],
                silent: true,
                label: { show: false },
                labelLine: { show: false },
                data: slices.map(({ name, color, value }) => ({ name, value, itemStyle: { color } })),
            }],
        })
    }, [contents])

    return <div ref={host} role="img" aria-label={label} className="size-full" />
}
