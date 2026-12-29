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
.overlay [hidden] { display: none; }
.tag { font-size: 11px; line-height: 1.2; }
.tag .name { display: block; }
.tag .bar { position: relative; width: 46px; height: 7px; margin: 0 auto; border-radius: 4px; overflow: hidden; }
.tag .bar.enemy { border-radius: 0; outline: 1px dashed var(--ui-hurt); }
.tag .bar i { position: absolute; left: 0; top: 0; bottom: 0; }
.tag .bar i.shield { top: auto; height: 3px; }
.note { font-weight: 700; font-size: 16px; }
.note.hurt { color: var(--ui-hurt) !important; }
.note.crit { color: var(--ui-crit) !important; font-size: 22px; }
.note.heal { color: var(--ui-heal) !important; }
.note.miss { color: var(--ui-miss) !important; font-weight: 400; font-size: 13px; }
.note.skill { font-size: 14px; padding: 1px 8px; border-radius: 4px; background: var(--ui-panel);
  color: var(--ui-text) !important; border: 1px solid var(--ui-border); text-shadow: none !important; }
/* A small picture: thicker bars, and larger signs that can still be told apart. */
.overlay.compact .tag .bar { width: 34px; height: 9px; }
.overlay.compact .tag .statuses { font-size: 12px; line-height: 1; }
.overlay.compact .note { font-size: 14px; }
.overlay.compact .note.crit { font-size: 17px; }
.overlay.compact .note.skill { font-size: 11px; padding: 0 5px; }
.tag .big { display: block; font-size: 17px; line-height: 1.1; }
.overlay.compact .tag .big { font-size: 13px; }
`;
