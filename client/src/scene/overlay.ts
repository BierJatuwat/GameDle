// What is written over the board: HP and shield bars, statuses, names. HTML, so that it stays sharp and
// readable at any size and moves with the board into the small window.

import type { Theme } from './theme';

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
}

export interface Note {
  x: number;
  y: number;
  text: string;
  kind: 'damage' | 'hurt' | 'crit' | 'heal' | 'miss' | 'skill';
  fade: number;
}

export class Overlay {
  private readonly root: HTMLDivElement;
  private readonly tags: HTMLDivElement[] = [];
  private readonly notes: HTMLDivElement[] = [];

  constructor(container: HTMLElement, private readonly theme: Theme) {
    this.root = container.ownerDocument.createElement('div');
    this.root.className = 'overlay';
    container.appendChild(this.root);
  }

  draw(tags: Tag[], notes: Note[], compact = false): void {
    this.root.classList.toggle('compact', compact);
    this.fill(this.tags, tags.length, () => {
      const element = this.make('tag', '<span class="big"></span><span class="name"></span><div class="bar"><i class="hp"></i>' +
        '<i class="shield"></i></div><span class="statuses"></span>');
      (element.querySelector('.bar') as HTMLElement).style.background = this.theme.bars.back;
      (element.querySelector('.shield') as HTMLElement).style.background = this.theme.bars.shield;
      return element;
    });
    tags.forEach((tag, i) => {
      const [big, name, bar, statuses] = this.tags[i].children as unknown as HTMLElement[];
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
