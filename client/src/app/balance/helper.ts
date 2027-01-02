// A browser that helps a running search (task 52). It measures what the server hands it and sends the numbers back;
// nothing here works out a score of its own, and the server checks what it is sent.

import { Injectable, signal } from '@angular/core';

/** What one worker takes of the machine's memory, in MB, measured in Chrome (task 52): the runtime's own and around it. */
const WORKER_MB = 150;
/** No more of the machine's memory than this share goes to the workers. */
const MEMORY_SHARE = 0.25;
const RETRY_MS = 1000;
const LOOK_MS = 3000;

/** How many workers may be chosen, and how many are chosen to begin with. */
export function cores(threads: number, memoryGb: number | undefined): { most: number; start: number } {
  // A browser that does not say is taken to have 4 GB.
  const room = Math.floor(((memoryGb ?? 4) * 1024 * MEMORY_SHARE) / WORKER_MB);
  const most = Math.max(1, Math.min(threads || 1, room));
  return { most, start: Math.max(1, Math.min(most, Math.floor((threads || 1) / 2))) };
}

export interface Mate { name: string; builds: number }
export interface Value { stage: number; clearMs: number | null }
interface Rules { seed: number; fights: number; quick: boolean; maxStage: number }
interface Chunk extends Rules { id: number; jobs: { build: string; preset: string }[] }
interface Answer { chunk: Chunk | null; mine: number; helped: number; team: Mate[]; banned: boolean }

export interface Helping {
  /** The run all of this is of. */
  run: string;
  state: 'looking' | 'loading' | 'helping';
  mine: number;
  helped: number;
  team: Mate[];
  message: string;
}

const NOBODY: Helping = { run: '', state: 'looking', mine: 0, helped: 0, team: [], message: '' };

function machine(): string {
  let id = localStorage.getItem('helper-machine');
  if (!id) {
    // Only to tell one browser from another, so it need not be hard to guess.
    id = `${Date.now().toString(36)}${Math.random().toString(36).slice(2, 12)}`;
    localStorage.setItem('helper-machine', id);
  }
  return id;
}

const wait = (ms: number): Promise<void> => new Promise((done) => setTimeout(done, ms));

class Gone extends Error {}
/** The server has other code or data than this page. */
class Other extends Error {}

@Injectable({ providedIn: 'root' })
export class HelperService {
  readonly helping = signal<Helping>(NOBODY);
  /** False when the server was built without the helper, or with one of other code. */
  readonly available = signal(false);
  readonly outdated = signal(false);

  private workers: Worker[] = [];
  private turn = 0;
  private code = '';
  private looking = 0;

  /** Keeps the list of who is helping up to date while this machine is not. */
  watch(run: string, data: string): () => void {
    const look = async (): Promise<void> => {
      try {
        const about = await (await fetch('/api/balance/help')).json() as { available: boolean; stale: boolean; code: string };
        this.available.set(about.available);
        this.outdated.set(about.stale);
        // A page loaded before the server was changed keeps the code it began with, and is told so when it asks.
        this.code ||= about.code;
        if (!about.available || this.helping().state !== 'looking') return;
        const answer = await this.send(run, data, about.code, 0);
        this.heard(run, answer);
      } catch {
        // The bar above says when the server is out of reach.
      }
    };
    if (this.helping().run !== run) {
      this.stop();
      this.helping.set({ ...NOBODY, run });
    }
    void look();
    clearInterval(this.looking);
    this.looking = window.setInterval(() => void look(), LOOK_MS);
    return () => clearInterval(this.looking);
  }

  /** Only ever on a press of the button. */
  async start(run: string, data: string, count: number): Promise<void> {
    const turn = ++this.turn;
    const set = (more: Partial<Helping>): void => this.helping.update((h) => ({ ...h, run, ...more }));
    set({ state: 'loading', message: '' });
    try {
      const files = await (await fetch(`/api/balance/runs/${run}/help/data`)).json() as { files: Record<string, string> };
      const text = JSON.stringify(files.files);
      const made = Array.from({ length: count }, () => new Worker('/browser-helper/helper-worker.js', { type: 'module' }));
      if (turn !== this.turn) {
        made.forEach((w) => w.terminate());
        return;
      }
      this.workers = made;
      const ready = await Promise.all(made.map((w) => this.call<{ ready: { content: string } }>(w, { files: text })));
      if (turn !== this.turn) return;
      if (ready[0].ready.content !== data) {
        this.stale(set);
        return;
      }

      set({ state: 'helping' });
      let chunk: number | undefined;
      let values: Value[] | undefined;
      while (turn === this.turn) {
        const answer = await this.send(run, data, this.code, count, chunk, values);
        if (turn !== this.turn) return;
        this.heard(run, answer);
        [chunk, values] = [undefined, undefined];
        if (answer.banned) {
          this.end('ผลจากเครื่องนี้ไม่ตรงกับที่ server วัดเอง จึงเลิกแจกงานให้ในรอบนี้');
          return;
        }
        if (!answer.chunk) {
          await wait(RETRY_MS);
          continue;
        }
        values = await this.measure(answer.chunk);
        chunk = answer.chunk.id;
      }
    } catch (error) {
      if (turn !== this.turn) return;
      if (error instanceof Other) {
        this.stale(set);
        return;
      }
      this.end(error instanceof Gone ? 'รอบนี้จบแล้ว' : `ช่วยรันต่อไม่ได้: ${(error as Error).message}`);
    }
  }

  stop(): void {
    const { run, state } = this.helping();
    const was = state !== 'looking';
    this.end('');
    // So that it leaves the list at once, and what it held goes to others.
    if (was && run) void this.send(run, '', this.code, 0).catch(() => undefined);
  }

  private end(message: string): void {
    this.turn++;
    this.workers.forEach((w) => w.terminate());
    this.workers = [];
    this.helping.update((h) => ({ ...h, state: 'looking', message }));
  }

  // The helper the server serves does not fit what is running: the page is loaded again, once.
  private stale(set: (more: Partial<Helping>) => void): void {
    this.end('');
    if (!sessionStorage.getItem('helper-reloaded')) {
      sessionStorage.setItem('helper-reloaded', '1');
      location.reload();
      return;
    }
    set({ message: 'ตัวช่วยที่ server มีไม่ตรงกับรอบที่รันอยู่ ให้เจ้าของ server build ตัวช่วยใหม่' });
  }

  private heard(run: string, answer: Answer): void {
    this.helping.update((h) => h.run === run
      // Looking says nothing of this machine's own count, so what it had stands.
      ? { ...h, mine: Math.max(h.mine, answer.mine), helped: answer.helped, team: answer.team }
      : h);
  }

  private async send(run: string, data: string, code: string, workers: number, chunk?: number, values?: Value[]): Promise<Answer> {
    const response = await fetch(`/api/balance/runs/${run}/help`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ machine: machine(), code, data, workers, chunk, values }),
    });
    if (response.status === 404) throw new Gone();
    if (response.status === 409) throw new Other();
    const answer = await response.json().catch(() => null) as (Answer & { error?: string }) | null;
    if (!response.ok || !answer) throw new Error(answer?.error ?? `${response.status}`);
    return answer;
  }

  // The chunk's measurements shared out to the workers, the values put back in the order asked.
  private async measure(chunk: Chunk): Promise<Value[]> {
    const values = new Array<Value>(chunk.jobs.length);
    const { seed, fights, quick, maxStage } = chunk;
    let next = 0;
    await Promise.all(this.workers.map(async (worker) => {
      while (next < chunk.jobs.length) {
        const index = next++;
        const answer = await this.call<{ value: Value }>(worker, {
          index, job: chunk.jobs[index], rules: { seed, fights, quick, maxStage },
        });
        values[index] = answer.value;
      }
    }));
    return values;
  }

  private call<T>(worker: Worker, message: unknown): Promise<T> {
    return new Promise((resolve, reject) => {
      worker.onmessage = ({ data }) => (data.error ? reject(new Error(data.error)) : resolve(data as T));
      worker.onerror = (event) => reject(new Error(event.message || 'worker หยุดทำงาน'));
      worker.postMessage(message);
    });
  }
}
