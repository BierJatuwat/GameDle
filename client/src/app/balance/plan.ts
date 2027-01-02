// The plan of a run as the run page holds it (task 53). The lists, the ready plans and every time come from the
// server; nothing here works any of them out. No Angular here, so that a test can read it.

export interface Plan {
  classes: string[];
  /** The most classes of one character; 0 is no limit. */
  maxClasses: number;
  levels: number[];
  presets: string[];
  companions: string[];
  perLine: number;
  minAvgMax: boolean;
  removal: boolean;
  seed: number;
}

export interface Shape { id: string; name: string; when: string; plan: Plan; seconds: number }

export interface PlanOptions {
  classes: string[];
  presets: string[];
  companions: string[];
  levels: { characterLevel: number; classLevels: number; itemTier: number }[];
  perLines: number[];
  maxSeed: number;
  ownerAbove: number;
  shapes: Shape[];
}

export interface Estimate {
  builds: number; seconds: number; low: number; high: number; rough: boolean; needsOwner: boolean; heaviest: string;
}

const same = (a: Plan, b: Plan) => JSON.stringify({ ...a, seed: 0 }) === JSON.stringify({ ...b, seed: 0 });

/** The ready plan these choices are, whatever the seed; '' is one of the player's own. */
export const shapeOf = (plan: Plan, shapes: readonly Shape[]): string => shapes.find((s) => same(s.plan, plan))?.id ?? '';

/** One of a list taken or given back, in the order of `all`. The last one cannot be given back. */
export function toggled<T>(chosen: readonly T[], id: T, all: readonly T[]): T[] {
  const next = chosen.includes(id) ? chosen.filter((x) => x !== id) : all.filter((x) => x === id || chosen.includes(x));
  return next.length ? next : [...chosen];
}

export function duration(seconds: number): string {
  if (seconds < 60) return `${Math.max(1, Math.round(seconds))} วินาที`;
  const minutes = Math.round(seconds / 60);
  if (minutes < 60) return `${minutes} นาที`;
  return `${Math.floor(minutes / 60)} ชม.${minutes % 60 ? ` ${minutes % 60} นาที` : ''}`;
}

/** What makes a run of these choices poor to decide by. */
export function cautions(plan: Plan, options: PlanOptions): string[] {
  const said: string[] = [];
  if (plan.perLine === options.perLines[0]) said.push(`${plan.perLine} build ต่อสาย = หยาบ อันดับใกล้กันอาจสลับ`);
  if (plan.presets.length < 3) said.push('กลุ่มศัตรูน้อย ผลบอกได้เฉพาะกลุ่มที่เลือก');
  if (plan.companions.length < options.companions.length) said.push('คู่หูไม่ครบทุกชนิด อันดับของสายที่พึ่งคู่หูอาจต่ำกว่าจริง');
  if (plan.classes.length < options.classes.length) said.push('อาชีพไม่ครบ เทียบกับรอบที่ใช้ทุกอาชีพได้เฉพาะบางสาย');
  return said;
}

/** A plan in one line, for the queue and the history. */
export function summary(plan: Plan, options: PlanOptions | null): string {
  const of = (chosen: unknown[], all: unknown[] | undefined, word: string) =>
    all && chosen.length === all.length ? `${word}ทั้งหมด` : `${word} ${chosen.length}`;
  return [
    of(plan.classes, options?.classes, 'อาชีพ'),
    plan.maxClasses ? `สูงสุด ${plan.maxClasses} อาชีพ` : 'ไม่จำกัดจำนวนอาชีพ',
    `เลเวล ${plan.levels.join('/')}`,
    of(plan.presets, options?.presets, 'กลุ่ม'),
    of(plan.companions, options?.companions, 'คู่หู'),
    `${plan.perLine} ต่อสาย`,
    ...(plan.minAvgMax ? ['Min/Avg/Max'] : []),
    ...(plan.removal ? ['ถอดทีละอย่าง'] : []),
  ].join(' · ');
}

/** Runs asks one after another and keeps the answer of the last one asked only, late as an older one may come. */
export function latestOnly<A, R>(ask: (asked: A) => Promise<R>, take: (answer: R) => void, fail: (error: unknown) => void) {
  let last = 0;
  return async (asked: A): Promise<void> => {
    const mine = ++last;
    try {
      const answer = await ask(asked);
      if (mine === last) take(answer);
    } catch (error) {
      if (mine === last) fail(error);
    }
  };
}
