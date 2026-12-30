// The 3D board as any page can use it: put it in a box, give it a fight, and ask for a moment. It has no
// clock of its own. Built on its own as play/board.js (tools/build-board.mjs) for pages without Angular;
// the page for looking at effects uses this same code.

import { SHAPES } from '../../../src/IdleRpg.Web/wwwroot/enemies.js';
import { loadLooks } from '../../../src/IdleRpg.Web/wwwroot/looks.js';
import { namer } from '../../../src/IdleRpg.Web/wwwroot/names.js';
import { problems, type Scripts } from '../replay/kit/script';
import type { FightState } from '../replay/state';
import type { Fight } from '../replay/types';
import type { EffectLooks } from '../scene/effects';
import { BOARD_FONT, BOARD_STYLE } from '../scene/look';
import { compose, type ModelLooks, type OwnModels } from '../scene/models';
import type { Kind } from '../scene/overlay';
import { FightStage, type Words } from '../scene/stage';
import { calmFirst, keepCalm } from './calm';
import { json } from './json';
import { openMini } from './mini';
import { choiceFirst, keepChoice, Pace, type Choice } from './quality';
import { dress, loadTheme, themeId } from './theme';

/** Why the board cannot be shown, for the page to put into words. */
export type Trouble =
  /** This browser gives no WebGL. */
  | 'webgl'
  /** The fight has none of what tells the board how to draw it. */
  | 'fight'
  /** A model could not be fetched. */
  | 'model'
  /** The board's own data could not be fetched. */
  | 'data';

export class BoardError extends Error {
  constructor(readonly trouble: Trouble, cause: unknown) {
    super(cause instanceof Error ? cause.message : String(cause));
  }
}

export interface BoardOptions {
  /** Where models/, themes/ and the rest are; beside this file unless said otherwise. */
  base?: string;
  theme?: string;
  /** The browser took the picture away. The board is of no more use and should be disposed. */
  lost?: () => void;
}

/** Pictures further apart than this look slow. The small window is only drawn half as often to begin with. */
const SLOW_MS = 24;
const SLOW_SMALL_MS = 45;

const FACES: [subset: string, range: string][] = [
  ['thai', 'U+E01-E3A, U+E3F-E5B, U+200B-200D, U+25CC'],
  ['latin', 'U+20-7E, U+A0-FF, U+131, U+152-153, U+2013-2014, U+2018-201A, U+201C-201E, U+2022, U+2026'],
];

// A font cannot be brought in from inside a shadow; under a name of its own it changes nothing else.
function lendFonts(to: Window, base: string): void {
  const Face = (to as unknown as { FontFace: typeof FontFace }).FontFace;
  if ([...to.document.fonts].some((face) => face.family.includes(BOARD_FONT))) return;
  for (const [subset, unicodeRange] of FACES) {
    for (const weight of ['400', '700']) {
      const url = new URL(`fonts/noto-sans-thai-${subset}-${weight}-normal.woff2`, base);
      to.document.fonts.add(new Face(BOARD_FONT, `url(${url})`, { weight, unicodeRange, display: 'swap' }));
    }
  }
}

type EnemyLook = Omit<Kind, 'corners' | 'boss'> & { shape?: string; boss?: boolean };

// The kinds of enemy as the 2D board draws them: one list, from the server, for both.
const kindsOf = (enemies: Record<string, EnemyLook>): Record<string, Kind> =>
  Object.fromEntries(Object.entries(enemies).map(([id, enemy]) => [id, {
    ...enemy, boss: !!enemy.boss, corners: SHAPES[enemy.shape as keyof typeof SHAPES] ?? SHAPES.square,
  }]));

/** A fight kept from before the server sent what the board needs has none of it, or only a part. */
const drawable = (fight: Fight): boolean =>
  !!fight?.units && !!fight.looks && !!fight.board && Object.values(fight.looks).every((look) => !!look.poses && !!look.effects);

export class Board {
  private disposed = false;
  private small: Window | null = null;
  private choice: Choice = choiceFirst();
  private readonly pace = new Pace();

  private constructor(
    readonly element: HTMLElement, private readonly stage: FightStage, private readonly base: string,
    /** The skills that have an effect of their own. */
    readonly scripted: readonly string[],
  ) {}

  static async create(box: HTMLElement, options: BoardOptions = {}): Promise<Board> {
    const base = options.base ?? new URL('./', import.meta.url).href;
    const file = <T>(name: string) => json<T>(new URL(name, base).href);
    const [theme, own, looks, words, scripts, drawn] = await Promise.all([
      loadTheme(options.theme ?? themeId('', false), base), file<OwnModels>('models.json'), file<EffectLooks>('effects.json'),
      file<Words>('words.json'), file<Scripts>('skill-scripts.json'),
      // How the game's things are drawn is asked of the server each time the board is opened, not built in.
      // Without an answer the board still works, with pawns.
      loadLooks(new URL('../api/looks', base).href),
    ]).catch((error) => {
      throw new BoardError('data', error);
    });
    const wrong = problems(scripts);
    if (wrong.length > 0) throw new BoardError('data', `skill-scripts.json: ${wrong.join('; ')}`);

    const element = box.ownerDocument.createElement('div');
    element.className = 'board-3d';
    const inside = element.attachShadow({ mode: 'open' });
    const style = box.ownerDocument.createElement('style');
    style.textContent = BOARD_STYLE;
    const canvas = box.ownerDocument.createElement('canvas');
    canvas.setAttribute('aria-label', 'กระดานการสู้ 3D');
    inside.append(style, canvas);
    dress(element, theme);
    lendFonts(window, base);
    box.append(element);
    try {
      const models = compose(own, drawn as unknown as ModelLooks);
      const kinds = kindsOf(drawn.enemies as Record<string, EnemyLook>);
      const stage = new FightStage(canvas, inside, theme, models, looks, words, scripts, kinds, base);
      stage.calm = calmFirst();
      const board = new Board(element, stage, base, Object.keys(scripts.skills));
      canvas.addEventListener('webglcontextlost', () => {
        if (!board.disposed) options.lost?.();
      });
      return board;
    } catch (error) {
      element.remove();
      throw new BoardError('webgl', error);
    }
  }

  /** Takes on a fight. False when another was asked for before this one was ready. */
  async show(fight: Fight, skillNames: Record<string, string>): Promise<boolean> {
    if (!drawable(fight)) throw new BoardError('fight', 'no units or looks');
    try {
      this.stage.quality = this.choice === 'auto' ? this.pace.level : this.choice;
      return await this.stage.show(fight, namer(fight, skillNames));
    } catch (error) {
      if (this.disposed) return false;
      throw new BoardError('model', error);
    }
  }

  /** The first and last moment there is something to see: before 0, and after the fight has ended. */
  get start(): number {
    return this.stage.start;
  }

  get end(): number {
    return this.stage.end;
  }

  /** Meant to be called every frame, also while standing still: it follows the size of its box. */
  draw(t: number): void {
    if (this.disposed) return;
    this.stage.quality = this.choice === 'auto'
      ? this.pace.tell(performance.now(), this.small ? SLOW_SMALL_MS : SLOW_MS) : this.choice;
    this.stage.resize();
    this.stage.draw(t);
  }

  get calm(): boolean {
    return this.stage.calm;
  }

  /** Less shaking and flashing, remembered for the next visit. */
  set calm(on: boolean) {
    this.stage.calm = on;
    keepCalm(on);
  }

  /** How much is done for looks: chosen, or `auto`. Remembered for the next visit. */
  get quality(): Choice {
    return this.choice;
  }

  set quality(choice: Choice) {
    this.choice = choice;
    keepChoice(choice);
  }

  /** Moves the board into a small window that stays on top; it comes back when that is closed. */
  async openSmall(returned: () => void): Promise<Window> {
    this.small = await openMini(this.element, this.stage.shape, () => {
      this.small = null;
      returned();
    });
    lendFonts(this.small, this.base);
    return this.small;
  }

  closeSmall(): void {
    this.small?.close();
  }

  state(t: number): FightState | null {
    return this.stage.state(t);
  }

  scenesOf(source: string): ReturnType<FightStage['scenesOf']> {
    return this.stage.scenesOf(source);
  }

  /** For ?stats=1 and the automated checks. */
  counts(): ReturnType<FightStage['counts']> {
    return this.stage.counts();
  }

  cells(): { x: number; y: number }[] {
    return this.stage.cellsOnScreen();
  }

  dispose(): void {
    if (this.disposed) return;
    this.disposed = true;
    this.closeSmall();
    this.stage.dispose();
    this.element.remove();
  }
}

export const createBoard = (box: HTMLElement, options?: BoardOptions): Promise<Board> => Board.create(box, options);
