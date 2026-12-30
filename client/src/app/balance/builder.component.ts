// The tab where a user puts a graph together and keeps it for the team (task 48). What it adds up is in
// builder.ts, what is drawn in series.ts; this only asks and shows.

import { ChangeDetectionStrategy, Component, computed, input, output, signal } from '@angular/core';
import {
  aggregate, DIMS, HOWS, membersOf, missing, readSpec, settle, SHAPES, SOURCES, VALUES, whyNotBy, whyNotDim,
  whyNotFilter, whyNotHow, whyNotShape, writeSpec, type Dim, type Spec,
} from './builder';
import { ChartDirective, paint } from './charts';
import { ColourBook, seriesColour, SLOTS } from './colours';
import { grouped, multiLine, stacked, type Series } from './series';
import type { Results } from './types';

interface Saved { id: string; name: string; query: string; by: string; at: string; mayDelete: boolean }

interface Choice { id: string; name: string; why: string | null }

@Component({
  selector: 'app-builder',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ChartDirective],
  templateUrl: './builder.component.html',
  styleUrl: './balance.component.css',
})
export class BuilderComponent {
  readonly results = input.required<Results>();
  readonly run = input.required<string>();
  /** The choice as the address holds it. */
  readonly chart = input.required<string>();
  /** The run the address asks for, when it is not the one shown. */
  readonly asked = input('');
  readonly classColours = input.required<ReadonlyMap<string, number>>();
  readonly names = input.required<(kind: string, id: string) => string>();
  readonly changed = output<{ chart: string; run?: string }>();

  readonly SLOTS = SLOTS;
  readonly DIMS = DIMS;
  readonly SOURCES = SOURCES;
  readonly saved = signal<Saved[]>([]);
  readonly said = signal('');
  readonly title = signal('');
  readonly deleting = signal('');
  private readonly colours = new ColourBook();

  readonly spec = computed(() => settle(readSpec(this.chart())));
  readonly missing = computed(() => missing(this.results(), this.spec()));
  readonly table = computed(() => aggregate(this.results(), this.spec()));

  private choices(list: object, why: (id: never) => string | null): Choice[] {
    return Object.entries(list).map(([id, name]) => ({ id, name: name as string, why: why(id as never) }));
  }

  readonly selects = computed(() => {
    const s = this.spec();
    const dims = Object.entries(DIMS);
    return [
      { key: 'value', title: 'ค่า', now: s.value, choices: this.choices(VALUES, () => null) },
      { key: 'split', title: 'แบ่งตาม', now: s.split, choices: this.choices(DIMS, (d: Dim) => whyNotDim(s, d)) },
      {
        key: 'by', title: 'แบ่งสีตาม', now: s.by,
        choices: [{ id: '', name: 'ไม่แบ่ง', why: null }, ...dims.map(([id, name]) => ({ id, name, why: whyNotBy(s, id as Dim) }))],
      },
      { key: 'how', title: 'รวมค่าแบบ', now: s.how, choices: this.choices(HOWS, (h: never) => whyNotHow(s, h)) },
      { key: 'shape', title: 'ชนิดกราฟ', now: s.shape, choices: this.choices(SHAPES, (h: never) => whyNotShape(s, h)) },
    ];
  });

  /** Why each choice that cannot be taken cannot, said once for all that share a reason. */
  readonly refused = computed(() => this.selects().flatMap((select) => {
    const reasons = new Map<string, string[]>();
    for (const c of select.choices) if (c.why) reasons.set(c.why, [...(reasons.get(c.why) ?? []), c.name]);
    return [...reasons].map(([why, names]) => `${select.title} – ${names.join(', ')}: ${why}`);
  }));

  readonly filters = computed(() => (Object.keys(DIMS) as Dim[]).map((dim) => {
    const s = this.spec();
    const why = whyNotFilter(s, dim);
    return {
      dim, why, now: s.filters[dim],
      members: why ? [] : membersOf(this.results(), s.value, dim),
    };
  }));

  /** The things told apart by colour: the groups of "colour by", or the only series there is. */
  readonly keys = computed(() => this.table().series.map((s) => s.id));
  readonly picks = computed(() => {
    const keys = this.keys();
    const asked = this.spec().picks;
    return (asked === '-' ? [] : asked ? asked.split(',').filter((k) => keys.includes(k)) : keys).slice(0, SLOTS);
  });
  readonly slots = computed(() => {
    const s = this.spec();
    if (!s.by) return new Map([['', 1]]);
    // A class, or a line of one class, has its own colour; anything else takes the next free one.
    const fixed = s.by === 'class' || s.by === 'line' ? this.classColours() : new Map<string, number>();
    return this.colours.slots(this.picks(), fixed);
  });

  readonly series = computed<Series[]>(() => this.table().series.map((s) => ({
    name: this.spec().by ? this.label(this.spec().by as Dim, s.id) : VALUES[this.spec().value],
    values: s.cells.map((c) => c.value),
    slot: this.slots().get(s.id) ?? null,
  })));

  readonly labels = computed(() => this.table().split.map((id) => this.label(this.spec().split, id)));

  readonly option = computed(() => {
    const s = this.spec();
    const draw = s.shape === 'line' ? multiLine : s.shape === 'stack' ? stacked : grouped;
    return draw(paint, this.labels(), this.series());
  });

  /** Bars lie on their sides, so that any number of long names can be read: the height grows with them. */
  readonly height = computed(() => {
    const s = this.spec();
    if (s.shape === 'line') return 380;
    const bars = s.shape === 'stack' ? 1 : Math.max(1, this.series().length);
    return 90 + this.table().split.length * Math.max(24, bars * 9 + 8);
  });

  /** Lines keep room for the names at their ends, and scroll on a narrow screen. */
  readonly width = computed(() => (this.spec().shape === 'line' ? Math.max(480, 120 + 70 * this.table().split.length) : 320));

  constructor() {
    void this.load();
  }

  label(dim: Dim, id: string): string {
    if (dim === 'item' || dim === 'skill' || dim === 'stat' || dim === 'companion') return this.names()(dim, id);
    if (dim === 'weapon') return id || 'มือเปล่า';
    return id;
  }

  swatch(key: string): string {
    return `var(--${seriesColour(this.slots().get(key))})`;
  }

  set(key: string, event: Event): void {
    const value = (event.target as HTMLSelectElement).value;
    const field = key === 'value' ? 'value' : key as keyof Spec;
    // Series picked belong to what coloured them.
    this.ask({ ...this.spec(), [field]: value, ...(key === 'shape' || key === 'how' ? {} : { picks: '' }) });
  }

  filter(dim: Dim, event: Event): void {
    const value = (event.target as HTMLSelectElement).value;
    const filters = { ...this.spec().filters };
    // The first option is "all"; the empty id is a real one (no weapon).
    if (value === '*') delete filters[dim];
    else filters[dim] = value;
    this.ask({ ...this.spec(), filters });
  }

  toggle(key: string): void {
    const picks = this.picks();
    const next = picks.includes(key) ? picks.filter((k) => k !== key) : [...picks, key];
    this.ask({ ...this.spec(), picks: next.join(',') || '-' });
  }

  dropMissing(): void {
    const filters = { ...this.spec().filters };
    for (const m of this.missing()) delete filters[m.dim];
    this.ask({ ...this.spec(), filters });
  }

  private ask(spec: Spec): void {
    this.changed.emit({ chart: writeSpec(settle(spec)) });
  }

  show(chart: Saved): void {
    const asked = new URLSearchParams(chart.query);
    const run = asked.get('run') ?? '';
    asked.delete('run');
    this.title.set(chart.name);
    this.changed.emit({ chart: asked.toString(), run });
  }

  link(chart: Saved): string {
    const asked = new URLSearchParams(chart.query);
    const run = asked.get('run') ?? '';
    asked.delete('run');
    return `?${new URLSearchParams({ view: 'balance', tab: 'build', run, chart: asked.toString() })}`;
  }

  async save(): Promise<void> {
    const query = `${writeSpec(this.spec())}&${new URLSearchParams({ run: this.run() })}`;
    await this.send('/api/balance/charts', 'POST', { name: this.title(), query }, 'บันทึกแล้ว');
  }

  async remove(chart: Saved): Promise<void> {
    // Asked a second time on the button itself.
    if (this.deleting() !== chart.id) {
      this.deleting.set(chart.id);
      return;
    }
    this.deleting.set('');
    await this.send(`/api/balance/charts/${chart.id}`, 'DELETE', undefined, 'ลบแล้ว');
  }

  private async send(path: string, method: string, body: unknown, done: string): Promise<void> {
    try {
      const response = await fetch(path, {
        method,
        headers: { 'Content-Type': 'application/json' },
        body: body === undefined ? undefined : JSON.stringify(body),
      });
      const answer = await response.json().catch(() => null);
      this.said.set(response.ok ? done : answer?.error ?? `${response.status} ${response.statusText}`);
    } catch (error) {
      this.said.set((error as Error).message);
    }
    await this.load();
  }

  private async load(): Promise<void> {
    try {
      const response = await fetch('/api/balance/charts');
      if (response.ok) this.saved.set(await response.json());
    } catch {
      // The graph itself needs no list; the next change asks again.
    }
  }
}
