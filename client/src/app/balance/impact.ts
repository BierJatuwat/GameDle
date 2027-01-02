// What an impact check found (task 53), as the page shows it. Every number is one the simulator wrote.

export interface ImpactRow {
  level: number; preset: string; line: string; before: number; after?: number | null; change?: number | null;
  build?: string | null; companion?: string | null;
}

export interface ImpactResults {
  format: number;
  note: string;
  sameData: boolean;
  sameCode: boolean;
  levels: number[];
  presets: string[];
  gonePresets: string[];
  rows: ImpactRow[];
  illegal: { level: number; line: string; build: string; companion: string; reason: string }[];
}

export interface ImpactList {
  mayStart: boolean;
  suggested?: string | null;
  bases: { id: string; at: string; size: string; seed: number; pinned: boolean; seconds: number }[];
  checks: {
    base: string;
    view: {
      id: string; at: string; by: string; status: string; message?: string | null; position?: number | null;
      mayCancel: boolean; progress?: { done: number; total: number; secondsLeft?: number | null } | null;
    };
  }[];
}

/** The lines that rose or fell of each level and enemy group, the biggest first; groups with none are left out. */
export function moved(result: ImpactResults, most = 8) {
  return result.levels.flatMap((level) => result.presets.map((preset) => {
    const rows = result.rows.filter((r) => r.level === level && r.preset === preset && r.change);
    const by = (up: boolean) => rows.filter((r) => (r.change! > 0) === up)
      .sort((a, b) => Math.abs(b.change!) - Math.abs(a.change!)).slice(0, most);
    return { level, preset, up: by(true), down: by(false) };
  })).filter((g) => g.up.length || g.down.length)
    .sort((a, b) => biggest(b) - biggest(a));
}

const biggest = (g: { up: ImpactRow[]; down: ImpactRow[] }) =>
  Math.max(0, ...[...g.up, ...g.down].map((r) => Math.abs(r.change!)));

/** What has to be said before the numbers are read. */
export function about(result: ImpactResults): string[] {
  const said = [result.note];
  if (result.sameData && result.sameCode) said.push('ข้อมูลเกมและโค้ดไม่ต่างจากรอบฐาน ไม่มีอะไรเปลี่ยน');
  else if (result.sameData) said.push('ข้อมูลเกมเหมือนรอบฐาน แต่โค้ดต่างกัน');
  if (result.gonePresets.length) said.push(`กลุ่มศัตรูที่ไม่มีแล้ว ไม่ได้วัด: ${result.gonePresets.join(', ')}`);
  return said;
}
