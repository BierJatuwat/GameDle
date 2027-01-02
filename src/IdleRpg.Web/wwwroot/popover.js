// One small box that explains the thing it hangs from. A pointer resting on the thing, a press or a tap,
// or the keyboard's focus opens it; Escape and a press outside close it. The pointer may go into it.

let box = null;
let anchor = null;
let timer = 0;

const later = (run, ms) => { clearTimeout(timer); timer = setTimeout(run, ms); };
const inside = (node) => !!node && (box.contains(node) || anchor?.contains(node));

function make() {
  box = document.createElement('div');
  box.className = 'popover';
  box.id = 'popover';
  box.setAttribute('role', 'tooltip');
  box.hidden = true;
  box.addEventListener('pointerenter', () => clearTimeout(timer));
  box.addEventListener('pointerleave', (e) => { if (e.pointerType === 'mouse') later(close, 250); });
  document.body.append(box);
  addEventListener('keydown', (e) => {
    if (e.key !== 'Escape' || box.hidden) return;
    e.preventDefault();
    if (box.contains(document.activeElement)) anchor.focus();
    close();
  }, true);
  addEventListener('pointerdown', (e) => { if (!box.hidden && !inside(e.target)) close(); }, true);
  addEventListener('scroll', (e) => { if (!box.hidden && e.target !== box) place(); }, { capture: true, passive: true });
  addEventListener('resize', () => { if (!box.hidden) place(); });
}

export function close() {
  clearTimeout(timer);
  if (!box || box.hidden) return;
  box.hidden = true;
  anchor?.removeAttribute('aria-describedby');
  anchor = null;
}

// Under the thing, or over it when there is more room there, and never over the thing itself.
function place() {
  if (!anchor?.isConnected) return close();
  const at = anchor.getBoundingClientRect();
  const gap = 6;
  const edge = 8;
  box.style.maxHeight = '';
  const below = innerHeight - at.bottom - gap - edge;
  const above = at.top - gap - edge;
  const under = box.offsetHeight <= below || below >= above;
  box.style.maxHeight = `${Math.max(80, under ? below : above)}px`;
  box.style.top = `${under ? at.bottom + gap : at.top - gap - box.offsetHeight}px`;
  box.style.left = `${Math.max(edge, Math.min(at.left, document.documentElement.clientWidth - box.offsetWidth - edge))}px`;
}

function open(node, content) {
  clearTimeout(timer);
  if (!box) make();
  if (anchor === node && !box.hidden) return;
  close();
  anchor = node;
  box.replaceChildren(...content());
  // A modal dialog covers the page: the box has to be inside it to be seen.
  const host = node.closest('dialog') ?? document.body;
  if (box.parentNode !== host) host.append(box);
  box.hidden = false;
  node.setAttribute('aria-describedby', box.id);
  place();
}

/** Makes the node open the box. content() returns the nodes to show; it is asked at each opening. */
export function explain(node, content) {
  node.addEventListener('pointerenter', (e) => { if (e.pointerType === 'mouse') later(() => open(node, content), 150); });
  node.addEventListener('pointerleave', (e) => { if (e.pointerType === 'mouse') later(close, 250); });
  node.addEventListener('focus', () => open(node, content));
  node.addEventListener('blur', (e) => { if (!box?.contains(e.relatedTarget)) later(close, 200); });
  node.addEventListener('click', (e) => { e.preventDefault(); e.stopPropagation(); open(node, content); });
  return node;
}
