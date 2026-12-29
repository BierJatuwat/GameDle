// The style of the board and of what is written over it. It lives inside the board's own shadow, so that it
// neither reaches the page the board is put on nor is reached by it, and it goes along into the small window.

export const BOARD_FONT = 'Hexbound Board';

export const BOARD_STYLE = `
:host { all: initial; display: block; position: relative; width: 100%; height: 100%; overflow: hidden;
  font-family: '${BOARD_FONT}', 'Noto Sans Thai', system-ui, sans-serif; }
:host([hidden]) { display: none; }
canvas { display: block; width: 100%; height: 100%; outline: none; touch-action: pan-y; }
.overlay { position: absolute; inset: 0; pointer-events: none; overflow: hidden; }
.overlay > div { position: absolute; left: 0; top: 0; white-space: nowrap; text-align: center;
  color: var(--ui-damage); text-shadow: 0 1px 2px var(--ui-shadow), 0 0 4px var(--ui-shadow); }
/* A dark edge round every letter, so that it is read on dark ground and with fire behind it alike. */
.note, .tag .name, .tag .statuses, .tag .big { -webkit-text-stroke: 3px var(--ui-shadow); paint-order: stroke fill; }
.overlay [hidden] { display: none !important; }
.tag { font-size: 11px; line-height: 1.2; }
.tag .name { display: block; }
.tag .bar { position: relative; width: 46px; height: 7px; margin: 0 auto; border-radius: 2px; overflow: hidden;
  outline: 1px solid var(--ui-metal); box-shadow: 0 0 0 2px var(--ui-shadow); }
.tag .bar i.hp { box-shadow: inset 0 -2px 2px -1px var(--ui-shadow); }
.tag .bar.enemy { border-radius: 0; outline: 1px dashed var(--ui-hurt); }
.tag.boss .bar { outline-width: 2px; }
.tag .bar i { position: absolute; left: 0; top: 0; bottom: 0; }
.tag .bar i.shield { top: auto; height: 3px; }
.tag .kind { position: absolute; right: calc(50% + 25px); bottom: 0; width: 23px; height: 23px; margin-bottom: -7px; overflow: visible; }
.tag .kind polygon { stroke-width: 0.18; stroke-linejoin: miter; }
.tag .kind text { font-size: 1.25px; font-weight: 700; text-anchor: middle; fill: var(--ui-damage); text-shadow: none; }
.tag .statuses:not(:empty) + .kind { bottom: 13px; }
.tag.boss .bar { width: 76px; height: 11px; }
.tag.boss .kind { right: calc(50% + 40px); width: 36px; height: 36px; margin-bottom: -12px; }
.overlay > .card { display: flex; flex-direction: column; gap: 2px; max-width: min(240px, 80%); padding: 6px 10px; border-radius: 3px;
  white-space: normal; text-align: left; font-size: 12px; line-height: 1.4; color: var(--ui-text); text-shadow: none;
  background: var(--ui-panel); border: 1px solid var(--ui-metal); box-shadow: 0 0 0 1px var(--ui-shadow), inset 0 0 0 1px var(--ui-border); }
.card b { font-size: 13px; }
.note { font-weight: 700; font-size: 16px; }
.note.hurt { color: var(--ui-hurt) !important; }
.note.crit { color: var(--ui-crit) !important; font-size: 22px; }
.note.heal { color: var(--ui-heal) !important; }
.note.miss { color: var(--ui-miss) !important; font-weight: 400; font-size: 13px; }
.note.skill, .note.item { font-size: 14px; padding: 1px 9px; border-radius: 2px; background: var(--ui-panel); -webkit-text-stroke: 0;
  color: var(--ui-text) !important; border: 1px solid var(--ui-metal); text-shadow: none !important;
  box-shadow: 0 0 0 1px var(--ui-shadow), inset 0 0 0 1px var(--ui-border); }
.note.item { font-size: 12px; color: var(--ui-item) !important; border-color: var(--ui-item); }
/* A small picture: thicker bars, and larger signs that can still be told apart. */
.overlay.compact .tag .bar { width: 34px; height: 9px; }
.overlay.compact .tag .kind { right: calc(50% + 18px); width: 15px; height: 15px; margin-bottom: -3px; }
.overlay.compact .tag .kind text { display: none; }
.overlay.compact .tag.boss .bar { width: 50px; }
.overlay.compact .tag.boss .kind { right: calc(50% + 26px); width: 24px; height: 24px; margin-bottom: -7px; }
.overlay.compact .tag .statuses { font-size: 12px; line-height: 1; }
.overlay.compact .note { font-size: 14px; }
.overlay.compact .note.crit { font-size: 17px; }
.overlay.compact .note.skill, .overlay.compact .note.item { font-size: 11px; padding: 0 5px; }
.tag .big { display: block; font-size: 17px; line-height: 1.1; }
.overlay.compact .tag .big { font-size: 13px; }
`;
