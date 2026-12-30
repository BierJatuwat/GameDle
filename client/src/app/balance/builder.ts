// The graphs a user puts together (task 48): which values, split by what, coloured by what. It picks and adds
// up what a result file already holds and makes no score or order of its own. No Angular here, so that a test
// can hold what it says against the file. `aggregate` is the one place where several values become one.

import type { Results } from './types';

export type Value = 'stage' | 'clear' | 'gain' | 'usage';
export type Dim = 'line' | 'class' | 'preset' | 'companion' | 'weapon' | 'stat' | 'item' | 'skill';
export type How = 'mean' | 'max' | 'count';
export type Shape = 'bar' | 'stack' | 'line';

export const VALUES: Record<Value, string> = {
  stage: 'ด่านที่ไปถึง', clear: 'เวลาเคลียร์ (วิ)', gain: 'ด่านที่คู่หูเพิ่มให้', usage: 'อัตราการใช้ (%)',
};
export const DIMS: Record<Dim, string> = {
  line: 'สาย', class: 'คลาส', preset: 'กลุ่มศัตรู', companion: 'คู่หู', weapon: 'อาวุธ', stat: 'stat', item: 'ไอเทม',
  skill: 'สกิล',
};
export const HOWS: Record<How, string> = { mean: 'ค่าเฉลี่ย', max: 'ค่าสูงสุด', count: 'จำนวน' };
export const SHAPES: Record<Shape, string> = { bar: 'แท่งเรียงข้างกัน', stack: 'แท่งซ้อน', line: 'เส้น' };
/** Where each value comes from, said on the page. */
export const SOURCES: Record<Value, string> = {
  stage: 'ตัวดีสุดของแต่ละสายกับศัตรูแต่ละกลุ่ม (champions)',
  clear: 'ตัวดีสุดของแต่ละสายกับศัตรูแต่ละกลุ่ม (champions)',
  gain: 'ผลเทียบพาคู่หูกับไม่พา ของแต่ละสายกับศัตรูแต่ละกลุ่ม (gains)',
  usage: 'สัดส่วนของตัวดีสุดที่ใช้ของนั้น (uses)',
};

const DIM_IDS = Object.keys(DIMS) as Dim[];
/** The kinds of thing whose usage the simulator counts. */
const THINGS: Dim[] = ['stat', 'skill', 'item', 'weapon', 'companion'];

export interface Spec {
  value: Value;
  split: Dim;
  by: Dim | '';
  how: How;
  shape: Shape;
  filters: Partial<Record<Dim, string>>;
  /** The series coloured when there are more than eight, with commas; empty is the first eight. */
  picks: string;
}

export const FIRST_SPEC: Spec = { value: 'stage', split: 'line', by: '', how: 'mean', shape: 'bar', filters: {}, picks: '' };

export function readSpec(text: string): Spec {
  const asked = new URLSearchParams(text);
  const among = <T extends string>(key: string, list: object, otherwise: T) =>
    (Object.hasOwn(list, asked.get(key) ?? '') ? asked.get(key) as T : otherwise);
  return {
    value: among('v', VALUES, FIRST_SPEC.value),
    split: among('split', DIMS, FIRST_SPEC.split),
    by: among<Dim | ''>('by', DIMS, ''),
    how: among('how', HOWS, FIRST_SPEC.how),
    shape: among('shape', SHAPES, FIRST_SPEC.shape),
    filters: Object.fromEntries(DIM_IDS.filter((d) => asked.has(`f_${d}`)).map((d) => [d, asked.get(`f_${d}`)!])),
    picks: asked.get('picks') ?? '',
  };
}

export function writeSpec(spec: Spec): string {
  const asked = new URLSearchParams({ v: spec.value, split: spec.split, how: spec.how, shape: spec.shape });
  if (spec.by) asked.set('by', spec.by);
  for (const d of DIM_IDS) if (spec.filters[d] !== undefined) asked.set(`f_${d}`, spec.filters[d]!);
  if (spec.picks) asked.set('picks', spec.picks);
  return asked.toString();
}

export interface Row { value: number; in: Partial<Record<Dim, string[]>> }

const one = <T>(list: T[]) => [...new Set(list)];

/** Every value of the file that the graph may be made from, with the groups it belongs to. */
export function rowsOf(r: Results, value: Value): Row[] {
  const line = (name: string) => ({ line: [name], class: name.split('+') });
  if (value === 'usage') {
    return r.uses.map((u) => ({ value: u.share, in: { [u.kind]: [u.id], ...(u.line ? line(u.line) : {}) } }));
  }
  if (value === 'gain') {
    return r.gains.map((g) => ({
      value: g.stages, in: { ...line(g.line), preset: [g.preset], companion: [g.companion] },
    }));
  }
  const cards = new Map(r.builds.map((b) => [b.name, b]));
  return r.champions.flatMap((c) => {
    const card = cards.get(c.build);
    const found = value === 'stage' ? c.stage : c.clearMs === undefined ? undefined : c.clearMs / 1000;
    if (found === undefined) return [];
    return [{
      value: found,
      in: {
        ...line(c.line), preset: [c.preset], companion: [c.companion],
        ...(card ? {
          weapon: [card.weapon], item: one(Object.values(card.items)), skill: one([...card.skills, ...card.passives]),
        } : {}),
      },
    }];
  });
}

/** What a filter or a split can be set to, in the file's own order where it has one and by name where not. */
export function membersOf(r: Results, value: Value, dim: Dim): string[] {
  const found = one(rowsOf(r, value).flatMap((row) => row.in[dim] ?? []));
  const own: Partial<Record<Dim, string[]>> = {
    line: r.lines, preset: r.presets, companion: r.companions, class: r.lines.filter((l) => !l.includes('+')),
  };
  const order = own[dim] ?? [];
  const at = (id: string) => (order.includes(id) ? order.indexOf(id) : order.length);
  return found.sort((a, b) => at(a) - at(b) || a.localeCompare(b));
}

/** The one thing chosen in a filter, of the kinds whose usage is counted. */
const chosenThing = (spec: Spec) => THINGS.filter((d) => spec.filters[d] !== undefined);

/** Why a dimension cannot be split or coloured by; null when it can. */
export function whyNotDim(spec: Spec, dim: Dim): string | null {
  if (spec.value === 'usage') {
    if (dim === 'class') return 'อัตราการใช้นับต่อสาย รวมเป็นคลาสไม่ได้';
    if (dim === 'preset') return 'อัตราการใช้นับรวมทุกกลุ่มศัตรู';
    if (dim === 'line' && chosenThing(spec).length !== 1) return 'เลือกของหนึ่งอย่างในตัวกรองก่อน';
    return null;
  }
  if (dim === 'stat') return 'ไฟล์ผลบอกว่า stat ใดถูกใช้เฉพาะในอัตราการใช้';
  if (spec.value === 'gain' && ['weapon', 'item', 'skill'].includes(dim)) {
    return 'ผลเพิ่มจากคู่หูวัดต่อสายและกลุ่มศัตรู ไม่ได้ผูกกับ build';
  }
  return null;
}

export function whyNotBy(spec: Spec, dim: Dim): string | null {
  if (dim === spec.split) return 'ใช้แบ่งตามอยู่แล้ว';
  if (spec.value === 'usage' && !(dim === 'line' && spec.split !== 'line')) return 'อัตราการใช้แบ่งสีได้ด้วยสายเท่านั้น';
  return whyNotDim({ ...spec, split: dim === 'line' ? 'item' : spec.split }, dim === 'line' ? spec.split : dim);
}

export function whyNotHow(spec: Spec, how: How): string | null {
  return spec.value === 'usage' && how !== 'mean' ? 'อัตราการใช้มีค่าเดียวต่อช่อง' : null;
}

export function whyNotShape(spec: Spec, shape: Shape): string | null {
  if (shape !== 'stack') return null;
  if (spec.how !== 'count') return 'ซ้อนได้เฉพาะการนับจำนวน';
  return spec.by ? null : 'ต้องเลือกแบ่งสีก่อน';
}

export function whyNotFilter(spec: Spec, dim: Dim): string | null {
  if (spec.value === 'usage') {
    if (dim === 'class' || dim === 'preset') return whyNotDim(spec, dim);
    if (dim !== 'line' && dim !== spec.split && spec.split !== 'line') return 'อัตราการใช้นับทีละชนิด กรองข้ามชนิดไม่ได้';
    if (dim !== 'line' && spec.split === 'line' && chosenThing(spec).some((d) => d !== dim)) {
      return 'เลือกของได้ทีละหนึ่งอย่าง';
    }
    return null;
  }
  return whyNotDim(spec, dim);
}

/** The same choice with everything that cannot go together put right. */
export function settle(spec: Spec): Spec {
  const s: Spec = { ...spec, filters: { ...spec.filters } };
  if (s.value === 'usage') {
    s.how = 'mean';
    if (s.split === 'class' || s.split === 'preset') s.split = 'item';
    if (s.split === 'line' && chosenThing(s).length !== 1) s.split = 'item';
  } else if (whyNotDim(s, s.split)) {
    s.split = 'line';
  }
  for (const d of DIM_IDS) if (s.filters[d] !== undefined && whyNotFilter(s, d)) delete s.filters[d];
  if (s.by && whyNotBy(s, s.by)) s.by = '';
  if (whyNotShape(s, s.shape)) s.shape = 'bar';
  return s;
}

/** What the choice refers to that this file does not have. */
export function missing(r: Results, spec: Spec): { dim: Dim; id: string }[] {
  return DIM_IDS.flatMap((dim) => {
    const id = spec.filters[dim];
    return id === undefined || membersOf(r, spec.value, dim).includes(id) ? [] : [{ dim, id }];
  });
}

export interface Cell { value: number | null; count: number }
export interface Table {
  split: string[];
  /** One entry when nothing colours: its id is ''. */
  series: { id: string; cells: Cell[] }[];
  /** How many values of the file the graph was made from. */
  from: number;
}

/** The one place several values become one. A value counts in every group it belongs to. */
export function aggregate(r: Results, spec: Spec): Table {
  const thing = spec.value === 'usage' ? (spec.split === 'line' ? chosenThing(spec)[0] : spec.split) : undefined;
  // A share is of all champions, or of one line's: never the two added together.
  const perLine = spec.value === 'usage' && (spec.split === 'line' || spec.by === 'line' || spec.filters.line !== undefined);
  const rows = rowsOf(r, spec.value).filter((row) =>
    (spec.value !== 'usage' || (row.in[thing!] !== undefined && (row.in.line !== undefined) === perLine))
    && DIM_IDS.every((d) => spec.filters[d] === undefined || row.in[d]?.includes(spec.filters[d]!)));
  const members = (dim: Dim) => membersOf(r, spec.value, dim).filter((id) =>
    (spec.filters[dim] === undefined || spec.filters[dim] === id) && rows.some((row) => row.in[dim]?.includes(id)));
  // A line that does not use the thing has no row of its own, and its share is nothing.
  const split = spec.value === 'usage' && spec.split === 'line'
    ? r.lines.filter((l) => spec.filters.line === undefined || spec.filters.line === l)
    : members(spec.split);
  const by = spec.by ? (spec.value === 'usage' ? r.lines.filter((l) => !spec.filters.line || spec.filters.line === l) : members(spec.by)) : [''];
  const used = new Set<Row>();
  const series = by.map((id) => ({
    id,
    cells: split.map((at): Cell => {
      const found = rows.filter((row) => row.in[spec.split]?.includes(at) && (!spec.by || row.in[spec.by]?.includes(id)));
      found.forEach((row) => used.add(row));
      const values = found.map((row) => row.value);
      if (!values.length) return { value: spec.how === 'count' || spec.value === 'usage' ? 0 : null, count: 0 };
      const value = spec.how === 'count' ? values.length
        : spec.how === 'max' ? Math.max(...values)
          : values.reduce((a, b) => a + b, 0) / values.length;
      return { value: Math.round(value * 10) / 10, count: values.length };
    }),
  }));
  return { split, series, from: used.size };
}
