// What is written over the board: HP and shield bars, statuses, names. HTML, so that it stays sharp and
// readable at any size and moves with the board into the small window.

import type { Theme } from './theme';

/** How a kind of enemy is told apart from the others: the same shape and colours as on the 2D board. */
export interface Kind {
  label: string;
  /** What the player should know about it. */
  about: string;
  /** Corners around the middle, about 1 from it. */
  corners: number[][];
  fill: string;
  stroke: string;
  boss: boolean;
}

/** What is said of the unit that is pointed at. */
export interface Card {
  x: number;
  y: number;
  title: string;
  hp: string;
  statuses: string;
  about: string;
}

export interface Tag {
  x: number;
  y: number;
  hp: number;
  shield: number;
  enemy: boolean;
  statuses: string;
  /** Signs of what stops it acting, over its head. */
  big: string;
  name: string | null;
  kind: Kind | null;
}

export interface Note {
  x: number;
  y: number;
  text: string;
  kind: 'damage' | 'hurt' | 'crit' | 'heal' | 'miss' | 'skill' | 'item';
  fade: number;
}

export class Overlay {
  private readonly root: HTMLDivElement;
  private readonly tags: HTMLDivElement[] = [];
  private readonly notes: HTMLDivElement[] = [];
  private readonly card: HTMLDivElement;

  constructor(container: ShadowRoot, private readonly theme: Theme) {
    this.root = container.ownerDocument.createElement('div');
    this.root.className = 'overlay';
    container.appendChild(this.root);
    this.card = this.make('card', '<b></b><span></span><span></span><span></span>');
  }

  draw(tags: Tag[], notes: Note[], compact = false): void {
    this.root.classList.toggle('compact', compact);
    this.fill(this.tags, tags.length, () => {
      const element = this.make('tag', '<span class="big"></span><span class="name"></span><div class="bar"><i class="hp"></i>' +
        '<i class="shield"></i></div><span class="statuses"></span>' +
        '<svg class="kind" viewBox="-1.5 -1.5 3 3"><polygon/><text y="0.42"></text></svg>');
      (element.querySelector('.bar') as HTMLElement).style.background = this.theme.bars.back;
      (element.querySelector('.shield') as HTMLElement).style.background = this.theme.bars.shield;
      return element;
    });
    tags.forEach((tag, i) => {
      const [big, name, bar, statuses, sign] = this.tags[i].children as unknown as HTMLElement[];
      this.sign(sign, tag.kind);
      this.tags[i].classList.toggle('boss', !!tag.kind?.boss);
      big.textContent = tag.big;
      const [hp, shield] = bar.children as unknown as HTMLElement[];
      this.tags[i].style.transform = `translate(${tag.x}px, ${tag.y}px) translate(-50%, -100%)`;
      name.textContent = tag.name ?? '';
      hp.style.width = `${tag.hp * 100}%`;
      hp.style.background = tag.enemy ? this.theme.bars.hpEnemy : this.theme.bars.hp;
      // Sides differ in shape as well as colour: an enemy's bar is squared and dashed.
      bar.classList.toggle('enemy', tag.enemy);
      shield.style.width = `${Math.min(1, tag.shield) * 100}%`;
      statuses.textContent = tag.statuses;
    });
    this.fill(this.notes, notes.length, () => this.make('note', ''));
    notes.forEach((note, i) => {
      const element = this.notes[i];
      element.className = `note ${note.kind}`;
      element.textContent = note.text;
      element.style.opacity = String(note.fade);
      element.style.transform = `translate(${note.x}px, ${note.y}px) translate(-50%, -100%)`;
    });
  }

  private sign(sign: HTMLElement, kind: Kind | null): void {
    // An svg element has no `hidden` of its own.
    sign.toggleAttribute('hidden', !kind);
    if (!kind || sign.dataset['kind'] === kind.label) return;
    sign.dataset['kind'] = kind.label;
    const [shape, letter] = sign.children as unknown as SVGElement[];
    shape.setAttribute('points', kind.corners.map((corner) => corner.join(',')).join(' '));
    shape.setAttribute('fill', kind.fill);
    shape.setAttribute('stroke', kind.stroke);
    letter.textContent = kind.label[0];
  }

  /** The words about one unit, kept inside the picture; null for none. */
  tell(card: Card | null, width: number, height: number): void {
    this.card.hidden = !card;
    if (!card) return;
    const lines = this.card.children as unknown as HTMLElement[];
    [card.title, card.hp, card.statuses, card.about].forEach((text, i) => {
      if (lines[i].textContent !== text) lines[i].textContent = text;
      lines[i].hidden = text === '';
    });
    const { offsetWidth: w, offsetHeight: h } = this.card;
    const right = card.x + 28 + w < width ? card.x + 28 : card.x - 28 - w;
    const x = Math.max(4, Math.min(width - w - 4, right));
    const y = Math.max(4, Math.min(height - h - 4, card.y - h / 2));
    this.card.style.transform = `translate(${Math.round(x)}px, ${Math.round(y)}px)`;
  }

  private make(kind: string, inside: string): HTMLDivElement {
    const element = this.root.ownerDocument.createElement('div');
    element.className = kind;
    element.innerHTML = inside;
    this.root.appendChild(element);
    return element;
  }

  private fill(pool: HTMLDivElement[], wanted: number, make: () => HTMLDivElement): void {
    while (pool.length < wanted) pool.push(make());
    pool.forEach((element, i) => (element.hidden = i >= wanted));
  }

  dispose(): void {
    this.root.remove();
  }
}
