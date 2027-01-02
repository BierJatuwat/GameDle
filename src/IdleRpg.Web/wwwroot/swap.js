// Draws a part of a page again without moving the reader.
//
// Taking the old nodes out leaves the part empty for a moment, and when one of them had the focus
// the browser lays the page out just then and scrolls up to fit it. So the height is held while the
// nodes change, and the focus and the open boxes are put back on the new ones.

// A node is found again by the nearest thing with a name of its own (data-key or data-id).
const anchorOf = (node, host) => {
  const named = node.closest('[data-key], [data-id]');
  return named && host.contains(named) ? named : host;
};
const kindOf = (node) => node.tagName.toLowerCase() + (node.tagName === 'INPUT' ? `[type="${node.type}"]` : '');

function placeOf(node, host) {
  const anchor = anchorOf(node, host);
  const kind = kindOf(node);
  return {
    key: anchor === host ? null : anchor.dataset.key ?? anchor.dataset.id,
    kind,
    // A name that stays the same finds the control even when others of its kind come before it.
    label: node.ariaLabel,
    index: [...anchor.querySelectorAll(kind)].indexOf(node),
  };
}

function find(host, { key, kind, label, index }) {
  const anchor = key === null ? host : host.querySelector(`[data-key="${CSS.escape(key)}"], [data-id="${CSS.escape(key)}"]`);
  const all = [...(anchor?.querySelectorAll(kind) ?? [])];
  return (label && all.find((n) => n.ariaLabel === label)) || (all[index] ?? null);
}

// The nearest part of the page that scrolls.
function scroller(node) {
  for (let up = node.parentElement; up; up = up.parentElement) {
    if (/(auto|scroll)/.test(getComputedStyle(up).overflowY) && up.scrollHeight > up.clientHeight) return up;
  }
  return document.scrollingElement;
}

// The control in use and where it sits on the screen, until the reader moves on.
let held = null;
const restore = () => {
  if (held && document.activeElement === held.node) scroller(held.node).scrollTop += held.node.getBoundingClientRect().top - held.top;
};
for (const move of ['wheel', 'touchstart', 'pointerdown', 'keydown']) addEventListener(move, () => { held = null; }, { capture: true, passive: true });

// For a part that fills itself a moment after it is drawn, and so moves what is below it.
const grown = new ResizeObserver(restore);
export const follow = (node) => grown.observe(node);

/** Draws, then scrolls so that the control in use stays where it was on the screen. */
export function keepPlace(draw) {
  const node = document.activeElement;
  if (!node || node === document.body) return draw();
  const top = node.getBoundingClientRect().top;
  draw();
  const now = document.activeElement;
  held = now && now !== document.body ? { node: now, top } : null;
  restore();
}

export function swap(host, ...nodes) {
  const focused = host.contains(document.activeElement) && document.activeElement !== host ? document.activeElement : null;
  const place = focused && placeOf(focused, host);
  const open = [...host.querySelectorAll('details[open]')].map((d) => placeOf(d, host));

  host.style.minHeight = `${host.offsetHeight}px`;
  host.replaceChildren(...nodes);
  for (const p of open) {
    const box = find(host, p);
    if (box) box.open = true;
  }
  if (focused) {
    // The same node when it was only moved, its successor when it was drawn again.
    (host.contains(focused) ? focused : find(host, place))?.focus({ preventScroll: true });
  }
  host.style.minHeight = '';
}
