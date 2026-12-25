import { useEffect, useRef } from "react"
import * as echarts from "echarts/core"
import { CanvasRenderer } from "echarts/renderers"

echarts.use([CanvasRenderer])

/**
 * An ECharts instance that lives as long as the element `host` is put on. It follows that element's size and is
 * disposed with it. Each chart registers its own series type and sets its own option.
 */
export function useChart(onClick?: (seriesName: string) => void) {
    const host = useRef<HTMLDivElement>(null)
    const chart = useRef<echarts.ECharts | null>(null)
    // The click handler is bound once, so it reads the latest callback from here.
    const click = useRef(onClick)
    click.current = onClick

    useEffect(() => {
        const element = host.current!
        const instance = echarts.init(element)
        instance.on("click", event => click.current?.(event.seriesName!))
        // The observer also fires when it starts watching, and a resize() then would cut off the appear animation.
        const resized = new ResizeObserver(() => {
            if (element.clientWidth !== instance.getWidth() || element.clientHeight !== instance.getHeight()) {
                instance.resize()
            }
        })
        resized.observe(element)
        chart.current = instance
        return () => {
            resized.disconnect()
            instance.dispose()
            chart.current = null
        }
    }, [])

    return { host, chart }
}
