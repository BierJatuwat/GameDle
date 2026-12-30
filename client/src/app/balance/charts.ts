// The dashboard's graphs, with only the pieces of ECharts they use. Tooltips are drawn as text on the canvas,
// so nothing from a result file is ever read as HTML.

import { afterNextRender, Directive, effect, ElementRef, inject, input, OnDestroy, signal } from '@angular/core';
import { BarChart, CustomChart, HeatmapChart, LineChart } from 'echarts/charts';
import { GridComponent, TooltipComponent, VisualMapComponent } from 'echarts/components';
import { init, use, type EChartsType } from 'echarts/core';
import { CanvasRenderer } from 'echarts/renderers';
import type { Row } from './model';

use([BarChart, CustomChart, HeatmapChart, LineChart, GridComponent, TooltipComponent, VisualMapComponent, CanvasRenderer]);

export type Option = Record<string, unknown>;

/** The colours are the pages' own variables. */
export function paint(name: string): string {
  return getComputedStyle(document.documentElement).getPropertyValue(`--${name}`).trim();
}

const tooltip = () => ({
  renderMode: 'richText', confine: true, backgroundColor: paint('high'), borderColor: paint('outline'),
  textStyle: { color: paint('ink') },
});

const value = (more: Option = {}) => ({
  type: 'value', axisLabel: { color: paint('ink-soft') }, splitLine: { lineStyle: { color: paint('line') } }, ...more,
});

const names = (data: string[], more: Option = {}) => ({
  type: 'category', data, axisLabel: { color: paint('ink'), interval: 0 },
  axisLine: { lineStyle: { color: paint('line') } }, ...more,
});

/** One bar a name, from zero, with its number written beside it. */
export function bars(labels: string[], values: (number | null)[], chosen: string): Option {
  return {
    animation: false,
    grid: { left: 4, right: 40, top: 4, bottom: 4, containLabel: true },
    tooltip: tooltip(),
    xAxis: value({ min: 0, minInterval: 1 }),
    yAxis: names(labels, { inverse: true }),
    series: [{
      type: 'bar',
      data: values.map((v, i) => ({ value: v, itemStyle: { color: paint(labels[i] === chosen ? 'chart-mark' : 'chart-rest') } })),
      label: { show: true, position: 'right', color: paint('ink') },
    }],
  };
}

/** For each line three bars from the top: as it is (outline), the item put on (solid), rebuilt (dashed). */
export function steps(labels: string[], rows: { now: number; putOn?: number; rearranged?: number }[]): Option {
  const series = (values: (number | null)[], itemStyle: Option) => ({
    type: 'bar', data: values, itemStyle, label: { show: true, position: 'right', color: paint('ink') }, barGap: '10%',
  });
  return {
    animation: false,
    grid: { left: 4, right: 40, top: 4, bottom: 4, containLabel: true },
    tooltip: tooltip(),
    xAxis: value({ min: 0, minInterval: 1 }),
    yAxis: names(labels, { inverse: true }),
    series: [
      series(rows.map((r) => r.now), { color: 'transparent', borderColor: paint('ink-soft'), borderWidth: 1 }),
      series(rows.map((r) => r.putOn ?? null), { color: paint('chart-mark') }),
      // A quick check builds nothing anew, and an empty series would still take its room.
      ...(rows.some((r) => r.rearranged != null) ? [series(rows.map((r) => r.rearranged ?? null), {
        color: paint('chart-rest'), borderColor: paint('ink'), borderWidth: 1, borderType: 'dashed',
      })] : []),
    ],
  };
}

/** Min to max as a line, the middle four fifths as a box, the average as a mark. */
export function spreads(rows: Row[], labels: string[]): Option {
  const data = rows.map((r, i) => [i, r.rolls!.min, r.rolls!.p10, r.rolls!.avg, r.rolls!.p90, r.rolls!.max]);
  const low = Math.min(...rows.map((r) => r.rolls!.min));
  return {
    animation: false,
    grid: { left: 4, right: 20, top: 24, bottom: 4, containLabel: true },
    tooltip: {
      ...tooltip(),
      formatter: (p: { dataIndex: number }) => {
        const r = rows[p.dataIndex].rolls!;
        return `${labels[p.dataIndex]}\nต่ำสุด ${r.min} · เฉลี่ย ${r.avg} · สูงสุด ${r.max}\nช่วง 80% ${r.p10}–${r.p90}`;
      },
    },
    // The axis does not start at zero, and says so.
    xAxis: value({
      min: Math.max(0, Math.floor(low - 2)), position: 'top', name: 'ด่าน (ไม่เริ่มจาก 0)',
      nameLocation: 'middle', nameGap: 26, nameTextStyle: { color: paint('warning') },
    }),
    yAxis: names(labels, { inverse: true }),
    series: [{
      type: 'custom',
      data,
      encode: { x: [1, 2, 3, 4, 5], y: 0 },
      renderItem: (_: unknown, api: {
        value(i: number): number;
        coord(at: number[]): number[];
        size(of: number[]): number[];
      }) => {
        const at = (x: number) => api.coord([x, api.value(0)]);
        const half = Math.min(9, api.size([0, 1])[1] / 3);
        const [min, y] = at(api.value(1));
        const p10 = at(api.value(2))[0];
        const avg = at(api.value(3))[0];
        const p90 = at(api.value(4))[0];
        const max = at(api.value(5))[0];
        const stroke = { stroke: paint('ink-soft'), lineWidth: 1.5 };
        return {
          type: 'group',
          children: [
            { type: 'line', shape: { x1: min, y1: y, x2: max, y2: y }, style: stroke },
            { type: 'line', shape: { x1: min, y1: y - half / 2, x2: min, y2: y + half / 2 }, style: stroke },
            { type: 'line', shape: { x1: max, y1: y - half / 2, x2: max, y2: y + half / 2 }, style: stroke },
            {
              type: 'rect', shape: { x: p10, y: y - half, width: Math.max(2, p90 - p10), height: half * 2 },
              style: { fill: paint('chart-box'), stroke: paint('chart-mark') },
            },
            { type: 'line', shape: { x1: avg, y1: y - half, x2: avg, y2: y + half }, style: { stroke: paint('heading'), lineWidth: 3 } },
          ],
        };
      },
    }],
  };
}

/** Line by enemy group, each cell with its stage written in it. */
export function heat(lines: string[], presets: string[], rows: (number | null)[][], chosen: string): Option {
  const cells = rows.flatMap((row, y) => row.flatMap((v, x) => (v === null ? [] : [[x, y, v]])));
  const all = cells.map((c) => c[2]);
  return {
    animation: false,
    grid: { left: 4, right: 4, top: 4, bottom: 4, containLabel: true },
    tooltip: {
      ...tooltip(),
      formatter: (p: { value: number[] }) => `${lines[p.value[1]]}\n${presets[p.value[0]]}: ด่าน ${p.value[2]}`,
    },
    xAxis: names(presets, { position: 'top', axisLabel: { color: paint('ink'), interval: 0, rotate: 45 } }),
    yAxis: names(lines.map((l) => (l === chosen ? `▶ ${l}` : l)), { inverse: true }),
    visualMap: {
      show: false, min: Math.min(...all), max: Math.max(...all), dimension: 2,
      inRange: { color: [paint('lowest'), paint('chart-box'), paint('chart-mark')] },
    },
    series: [{
      type: 'heatmap',
      data: cells,
      label: { show: true, color: paint('heading'), textBorderColor: paint('lowest'), textBorderWidth: 3 },
      itemStyle: { borderColor: paint('surface'), borderWidth: 1 },
    }],
  };
}

/** A line of the game over several runs: named at its end, and only the chosen one stands out. */
export function lines(runs: string[], rows: { line: string; stages: (number | null)[] }[], chosen: string): Option {
  // Lines that end on the same stage share one label, or their names would be written over each other.
  const last = (r: { stages: (number | null)[] }) => r.stages.at(-1);
  const label = (r: (typeof rows)[number]) => {
    const same = rows.filter((other) => last(other) === last(r));
    return same[0] === r ? same.map((other) => (other.line === chosen ? `▶ ${other.line}` : other.line)).join(' · ') : '';
  };
  return {
    animation: false,
    grid: { left: 4, right: 260, top: 34, bottom: 4, containLabel: true },
    tooltip: tooltip(),
    xAxis: names(runs),
    yAxis: value({ scale: true, name: 'ด่าน (ไม่เริ่มจาก 0)', nameTextStyle: { color: paint('warning'), align: 'left' } }),
    series: rows.map((r) => {
      const on = r.line === chosen;
      return {
        type: 'line', name: r.line, data: r.stages, symbolSize: on ? 7 : 4, z: on ? 3 : 2,
        lineStyle: { color: paint(on ? 'chart-mark' : 'chart-rest-line'), width: on ? 3 : 1 },
        itemStyle: { color: paint(on ? 'chart-mark' : 'chart-rest-line') },
        endLabel: { show: label(r) !== '', formatter: label(r), color: paint('ink'), fontSize: 11 },
      };
    }),
  };
}

@Directive({ selector: '[appChart]' })
export class ChartDirective implements OnDestroy {
  readonly appChart = input.required<Option>();
  private readonly box = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;
  private readonly chart = signal<EChartsType | null>(null);
  private watch?: ResizeObserver;

  constructor() {
    afterNextRender(() => {
      const chart = init(this.box);
      this.watch = new ResizeObserver(() => chart.resize());
      this.watch.observe(this.box);
      this.chart.set(chart);
    });
    effect(() => this.chart()?.setOption(this.appChart(), { notMerge: true }));
  }

  ngOnDestroy(): void {
    this.watch?.disconnect();
    this.chart()?.dispose();
  }
}
