import { useEffect } from "react"
import * as echarts from "echarts/core"
import { RadarChart as RadarSeries } from "echarts/charts"

import { useChart } from "./use-chart"

echarts.use([RadarSeries])

type Series = {
    name: string
    color: string
    /** One value out of 100 per axis. */
    values: number[]
}

type Props = {
    axes: string[]
    series: Series[]
    /** The name of the series drawn on top, filled and with dots. */
    selected: string
    onPick: (name: string) => void
}

// The canvas cannot read Tailwind classes, so the theme's variables are resolved here.
const themeColor = (element: Element, variable: string) =>
    getComputedStyle(element).getPropertyValue(variable).trim()

/** A radar over a few series, out of 100. Clicking a shape picks its series. */
export function RadarChart({ axes, series, selected, onPick }: Props) {
    const { host, chart } = useChart(onPick)

    useEffect(() => {
        const element = host.current!
        const border = themeColor(element, "--border")
        chart.current!.setOption({
            radar: {
                indicator: axes.map(name => ({ name, min: 0, max: 100 })),
                clockwise: true,
                radius: "68%",
                splitNumber: 5,
                splitArea: { show: false },
                splitLine: { lineStyle: { color: border } },
                axisLine: { lineStyle: { color: border } },
                axisName: { color: themeColor(element, "--muted-foreground"), fontSize: 12 },
            },
            series: series.map(({ name, color, values }) => {
                const picked = name === selected
                return {
                    id: name,
                    name,
                    type: "radar",
                    z: picked ? 3 : 2,
                    symbol: "circle",
                    symbolSize: picked ? 7 : 0,
                    itemStyle: { color },
                    lineStyle: { color, width: picked ? 2.5 : 1.2, opacity: picked ? 1 : 0.35 },
                    areaStyle: { color, opacity: picked ? 0.22 : 0.04 },
                    emphasis: { disabled: true },
                    data: [{ name, value: values }],
                }
            }),
        })
    }, [axes, series, selected])

    return (
        <div
            ref={host}
            role="img"
            aria-label="Radar chart of the category scores of every system"
            className="aspect-square w-full"
        />
    )
}
