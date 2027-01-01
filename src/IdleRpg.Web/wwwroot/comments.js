// The team's comments, listed (task 52). What someone wrote is only ever put down as text.
import { may } from './who.js';
import { recount } from './comment-box.js';

const STATUS = { new: 'ใหม่', doing: 'กำลังทำ', done: 'เสร็จแล้ว', dropped: 'ไม่ทำ' };
const list = document.getElementById('list');
const said = document.getElementById('said');
const filter = document.getElementById('filter');
const answering = new Map(); // what is typed in each answer box, kept while the list is drawn anew
const editing = new Set();
let all = [];

const make = (tag, props = {}, ...children) => {
  const node = Object.assign(document.createElement(tag), props);
  node.append(...children);
  return node;
};

async function send(method, path, body) {
  const response = await fetch(path, { method, headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) });
  const answer = await response.json().catch(() => ({}));
  if (!response.ok) throw new Error(answer.error ?? response.statusText);
}

// Does a thing, then shows how it stands; a refusal is said under the thing it was asked of.
async function act(note, run) {
  try {
    await run();
    await load();
    recount();
  } catch (error) {
    note.textContent = error.message;
  }
}

const when = (one) => `${one.by} · ${one.at}${one.editedAt ? ' · แก้ไขแล้ว' : ''}`;

// The words of a comment or an answer, or the fields to change them.
function words(key, one, save, title) {
  if (!editing.has(key)) {
    const parts = [];
    if (title) parts.push(make('h2', { textContent: one.title }));
    parts.push(make('small', { textContent: when(one) }), make('p', { textContent: title ? one.detail : one.text }));
    if (one.mine) {
      parts.push(make('div', { className: 'comment-acts' },
        make('button', { type: 'button', textContent: 'แก้ข้อความ', onclick: () => { editing.add(key); draw(); } })));
    }
    return parts;
  }
  const head = title ? make('input', { value: one.title, maxLength: 120, required: true, ariaLabel: 'หัวข้อ' }) : null;
  const text = make('textarea', { value: title ? one.detail : one.text, rows: 4, maxLength: 4000, ariaLabel: 'ข้อความ' });
  const note = make('small', { role: 'status' });
  const form = make('form', {}, ...(head ? [head] : []), text, make('div', { className: 'comment-acts' },
    make('button', { type: 'submit', textContent: 'บันทึก' }),
    make('button', { type: 'button', textContent: 'ยกเลิก', onclick: () => { editing.delete(key); draw(); } }), note));
  form.onsubmit = (e) => {
    e.preventDefault();
    act(note, async () => { await save(head?.value, text.value); editing.delete(key); });
  };
  return [form];
}

function card(c) {
  const note = make('small', { role: 'status' });
  const status = make('span', { className: `status ${c.status}`, textContent: STATUS[c.status] });
  const moved = make('small', { textContent: c.statusBy ? `ปรับโดย ${c.statusBy} (${c.statusAt})` : '' });
  const pick = make('select', { ariaLabel: `สถานะของ ${c.title}` },
    ...Object.entries(STATUS).map(([value, name]) => new Option(name, value, false, value === c.status)));
  pick.onchange = () => act(note, () => send('POST', `/api/comments/${c.id}/status`, { status: pick.value }));

  const replies = c.replies.map((r) => make('div', {}, ...words(`${c.id}/${r.id}`, r,
    (_, text) => send('PUT', `/api/comments/${c.id}/replies/${r.id}`, { text }))));

  const box = make('textarea', { rows: 2, maxLength: 4000, value: answering.get(c.id) ?? '', ariaLabel: `ตอบ ${c.title}` });
  box.oninput = () => answering.set(c.id, box.value);
  const answer = make('form', {}, box, make('div', { className: 'comment-acts' },
    make('button', { type: 'submit', textContent: 'ตอบ' }), note));
  answer.onsubmit = (e) => {
    e.preventDefault();
    act(note, async () => {
      await send('POST', `/api/comments/${c.id}/replies`, { text: box.value });
      answering.delete(c.id);
    });
  };

  return make('article', {},
    make('div', { className: 'comment-acts' }, status, ...(may('gm') ? [pick] : []), moved),
    ...words(c.id, c, (title, detail) => send('PUT', `/api/comments/${c.id}`, { title, detail }), true),
    make('small', { textContent: `คำตอบ ${c.replies.length}` }),
    ...(replies.length ? [make('div', { className: 'replies' }, ...replies)] : []),
    answer);
}

function draw() {
  const shown = all.filter((c) => !filter.value || c.status === filter.value);
  said.textContent = shown.length ? '' : all.length ? 'ไม่มีเรื่องในสถานะนี้' : 'ยังไม่มีคอมเมนต์';
  list.replaceChildren(...shown.map(card));
}

async function load() {
  const response = await fetch('/api/comments');
  const answer = await response.json().catch(() => ({}));
  if (!response.ok) throw new Error(answer.error ?? 'เปิดไม่ได้');
  all = answer;
  draw();
}

filter.append(new Option('ทุกสถานะ', ''), ...Object.entries(STATUS).map(([value, name]) => new Option(name, value)));
filter.onchange = draw;
const failed = (error) => { said.textContent = error.message; };
addEventListener('comment-sent', () => load().catch(failed));
load().catch(failed);
