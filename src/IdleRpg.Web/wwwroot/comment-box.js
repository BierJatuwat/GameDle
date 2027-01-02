// The team's comments, reachable from every page: a button in the corner that writes one, and the last tab
// of the menu that lists them (task 52). It is not tied to what the page shows and attaches no link.
const DRAFT = 'hexbound-comment-draft';

const make = (tag, props = {}, ...children) => {
  const node = Object.assign(document.createElement(tag), props);
  node.append(...children);
  return node;
};

const sheet = make('link', { rel: 'stylesheet', href: '/comments.css' });
document.head.append(sheet);
// The pages of /play/ do not all fetch the icons' font; without it the icons show as their names.
const ICONS = 'https://fonts.googleapis.com/css2?family=Material+Symbols+Outlined&display=block';
if (!document.querySelector(`link[href="${ICONS}"]`)) document.head.append(make('link', { rel: 'stylesheet', href: ICONS }));

// Kept as it is typed: closing the box, or the page, loses nothing.
const draft = {
  read() {
    try { return JSON.parse(localStorage.getItem(DRAFT)) ?? {}; } catch { return {}; }
  },
  write(words) {
    try { localStorage.setItem(DRAFT, JSON.stringify(words)); } catch { /* a browser that keeps nothing */ }
  },
};

const count = make('b', { className: 'comment-count', hidden: true });

export async function recount() {
  const answer = await fetch('/api/comments/open').then((r) => (r.ok ? r.json() : null)).catch(() => null);
  if (!answer) return;
  count.textContent = String(answer.open);
  count.hidden = !answer.open;
  count.title = `เรื่องใหม่หรือกำลังทำ ${answer.open}`;
}

function write() {
  const kept = draft.read();
  const title = make('input', { maxLength: 120, value: kept.title ?? '', required: true });
  const detail = make('textarea', { rows: 6, maxLength: 4000, value: kept.detail ?? '' });
  const said = make('p', { role: 'status' });
  const send = make('button', { type: 'submit', textContent: 'ส่ง', className: 'primary' });
  const shut = make('button', { type: 'button', textContent: 'ปิด' });
  const form = make('form', {},
    make('h3', { textContent: 'เขียนคอมเมนต์' }),
    make('label', {}, 'หัวข้อ', title),
    make('label', {}, 'รายละเอียด', detail),
    said,
    make('div', { className: 'comment-acts' }, send, shut));
  const dialog = make('dialog', { className: 'comment-box' }, form);
  const keep = () => draft.write({ title: title.value, detail: detail.value });
  title.oninput = keep;
  detail.oninput = keep;
  shut.onclick = () => dialog.close();
  form.onsubmit = async (e) => {
    e.preventDefault();
    send.disabled = true;
    try {
      const response = await fetch('/api/comments', {
        method: 'POST', headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ title: title.value, detail: detail.value }),
      });
      const answer = await response.json().catch(() => ({}));
      if (!response.ok) throw new Error(answer.error ?? response.statusText);
      draft.write({});
      title.value = '';
      detail.value = '';
      said.textContent = 'ส่งแล้ว ขอบคุณ';
      recount();
      dispatchEvent(new CustomEvent('comment-sent'));
    } catch (error) {
      said.textContent = `ส่งไม่ได้: ${error.message}`;
    }
    send.disabled = false;
  };
  dialog.addEventListener('close', () => dialog.remove());
  document.body.append(dialog);
  dialog.showModal();
  title.focus();
}

const icon = (name) => make('span', { className: 'icon', ariaHidden: 'true', textContent: name });

const button = make('button', { type: 'button', className: 'comment-fab', title: 'เขียนคอมเมนต์', onclick: write },
  icon('add_comment'));
button.setAttribute('aria-label', 'เขียนคอมเมนต์');
document.body.append(button);

const tab = make('a', { href: '/comments.html' }, icon('forum'), 'คอมเมนต์', count);
if (location.pathname.endsWith('/comments.html')) tab.setAttribute('aria-current', 'page');

// Some pages draw their menu after this runs, so it is waited for.
function join() {
  const nav = document.querySelector('nav.modes');
  if (!nav) return false;
  nav.append(tab);
  return true;
}
if (!join()) {
  const watch = new MutationObserver(() => { if (join()) watch.disconnect(); });
  watch.observe(document.body, { childList: true, subtree: true });
}
recount();
