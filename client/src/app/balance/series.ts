// Graphs of several series: how they are told apart is the same for all of them (task 48). No Angular here,
// so that a test can read what would be drawn.

import { seriesColour } from './colours';

export type Option = Record<string, unknown>;
export type Paint = (name: string) => string;

export interface Series { name: string; values: (number | null)[]; slot: number | null }

/** Up to this many series are also named beside their own marks. */
export const DIRECT_LABELS = 4;

const axes = (paint: Paint, labels: string[]) => ({
  xAxis: {
    type: 'category', data: labels, axisLabel: { color: paint('ink'), interval: 0 },
    axisLine: { lineStyle: { color: paint('line') } },
  },
  yAxis: { type: 'value', axisLabel: { color: paint('ink-soft') }, splitLine: { lineStyle: { color: paint('line') } } },
});

const tooltip = (paint: Paint) => ({
  renderMode: 'richText', confine: true, backgroundColor: paint('high'), borderColor: paint('outline'),
  textStyle: { color: paint('ink') },
});

/** A legend whenever there is more than one series to tell apart. */
const legend = (paint: Paint, names: string[]) =>
  (names.length > 1 ? { legend: { data: names, top: 0, textStyle: { color: paint('ink') } } } : {});

/**
 * One line a series. Those with a slot are coloured, listed in the legend and, when few, named at their end;
 * the rest stand behind them in grey.
 */
export function multiLine(paint: Paint, at: string[], series: Series[], axis?: string): Option {
  const shown = series.filter((s) => s.slot !== null);
  const direct = shown.length <= DIRECT_LABELS;
  // Lines that end at the same value share one label, or their names would be written over each other.
  const label = (s: Series) => {
    const same = shown.filter((other) => other.values.at(-1) === s.values.at(-1));
    return direct && same[0] === s ? same.map((other) => other.name).join(' · ') : '';
  };
  return {
    animation: false,
    grid: { left: 4, right: direct ? 200 : 16, top: 56, bottom: 4, containLabel: true },
    tooltip: tooltip(paint),
    ...legend(paint, shown.map((s) => s.name)),
    ...axes(paint, at),
    // An axis that does not start at zero says so, in the words given.
    ...(axis ? { yAxis: { ...axes(paint, at).yAxis, scale: true, name: axis, nameTextStyle: { color: paint('warning'), align: 'left' } } } : {}),
    series: series.map((s) => {
      const on = s.slot !== null;
      return {
        type: 'line', name: s.name, data: s.values, z: on ? 3 : 2, symbol: 'circle', symbolSize: 8, showSymbol: on,
        lineStyle: { color: paint(seriesColour(s.slot)), width: on ? 2 : 1 },
        itemStyle: { color: paint(seriesColour(s.slot)) },
        endLabel: { show: on && label(s) !== '', formatter: label(s), color: paint('ink'), fontSize: 11 },
      };
    }),
  };
}

// Bars lie on their sides: the names are read across, however many and long.
const sideways = (paint: Paint, labels: string[]) => {
  const { xAxis, yAxis } = axes(paint, labels);
  return { xAxis: { ...yAxis, position: 'top' }, yAxis: { ...xAxis, inverse: true } };
};

/** Bars beside one another, a series each; one series alone has one colour and needs no legend. */
export function grouped(paint: Paint, labels: string[], series: Series[]): Option {
  return {
    animation: false,
    grid: { left: 4, right: series.length > 1 && series.length <= DIRECT_LABELS ? 110 : 40, top: 56, bottom: 4, containLabel: true },
    tooltip: tooltip(paint),
    ...legend(paint, series.filter((s) => s.slot !== null).map((s) => s.name)),
    ...sideways(paint, labels),
    series: series.map((s) => ({
      type: 'bar', name: s.name, data: s.values, barGap: '20%', barCategoryGap: 6,
      itemStyle: { color: paint(seriesColour(s.slot)) },
      label: series.length === 1
        ? { show: true, position: 'right', color: paint('ink') }
        : {
          show: s.slot !== null && series.length <= DIRECT_LABELS, position: 'right', color: paint('ink'), fontSize: 11,
          formatter: (p: { dataIndex: number }) => (p.dataIndex === 0 ? s.name : ''),
        },
    })),
  };
}

/** One bar a label, its parts one on another with a gap of the ground between them. */
export function stacked(paint: Paint, labels: string[], series: Series[]): Option {
  return {
    animation: false,
    grid: { left: 4, right: 4, top: 56, bottom: 4, containLabel: true },
    tooltip: tooltip(paint),
    ...legend(paint, series.map((s) => s.name)),
    ...sideways(paint, labels),
    series: series.map((s) => ({
      type: 'bar', name: s.name, data: s.values, stack: 'all',
      itemStyle: { color: paint(seriesColour(s.slot)), borderColor: paint('low'), borderWidth: 2 },
      label: series.length <= DIRECT_LABELS
        ? { show: true, position: 'inside', formatter: (p: { dataIndex: number }) => (p.dataIndex === 0 ? s.name : ''), color: paint('heading'), textBorderColor: paint('lowest'), textBorderWidth: 3 }
        : { show: false },
    })),
  };
}
