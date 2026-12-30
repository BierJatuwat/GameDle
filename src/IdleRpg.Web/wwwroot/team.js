// Sharing what is on the page and saying what is wrong with it (task 41).
import { may } from './who.js';

const make = (tag, props = {}, ...children) => {
  const node = Object.assign(document.createElement(tag), props);
  node.append(...children);
  return node;
};

async function send(path, body) {
  const response = await fetch(path, {
    method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body),
  });
  const answer = await response.json().catch(() => ({}));
  if (!response.ok) throw new Error(answer.error ?? response.statusText);
  return answer;
}

const here = () => location.pathname.split('/').pop() || 'index.html';

let offered = null; // what this page can share, if anything

const linkTo = async (what) => `${what.page}?share=${(await send('/api/share', { what })).id}`;

/** A page says how to write down what it is showing; null while it shows nothing. */
export function offer(read) {
  offered = read;
  shareButton.hidden = false;
}

/** What was shared by the link this page was opened with; null when it was not opened with one. */
export async function shared() {
  const asked = new URLSearchParams(location.search);
  if (asked.has('run')) return fromRun(asked);
  const id = asked.get('share');
  if (!id) return null;
  const response = await fetch(`/api/share/${encodeURIComponent(id)}`);
  const answer = await response.json().catch(() => ({}));
  if (!response.ok) return { error: answer.error ?? 'เปิดลิงก์ไม่ได้' };
  return {
    what: answer.share.what,
    note: `เปิดจากลิงก์ของ ${answer.share.by} (${answer.share.at})${
      answer.changed ? ' · ข้อมูลเกมเปลี่ยนไปแล้วหลังจากแชร์ ผลอาจไม่เหมือนเดิม' : ''}`,
  };
}

// A build of a search run, from the balance dashboard: the fight it was measured with, or the build alone.
async function fromRun(asked) {
  const [run, build] = [asked.get('run'), asked.get('build') ?? ''];
  const response = await fetch(`/api/balance/runs/${encodeURIComponent(run)}/builds/${encodeURIComponent(build)}`
    + `?companion=${encodeURIComponent(asked.get('companion') ?? '')}`);
  const custom = await response.json().catch(() => ({}));
  if (!response.ok) return { error: custom.error ?? 'เปิด build ของรอบนี้ไม่ได้' };
  const fight = asked.has('stage');
  return {
    what: fight
      ? {
        kind: 'fight', path: '/api/battle', time: 0,
        body: { custom, stage: Number(asked.get('stage')), preset: asked.get('preset'), seed: Number(asked.get('seed')) },
      }
      : { kind: 'build', build: custom },
    note: `build ${build} จากแดชบอร์ด balance (ใช้ข้อมูลเกมปัจจุบัน)`,
  };
}

function box(title, ...children) {
  const dialog = make('dialog', { className: 'team-box' },
    make('h3', { textContent: title }), ...children,
    make('button', { type: 'button', textContent: 'ปิด', onclick: () => dialog.close() }));
  dialog.addEventListener('close', () => dialog.remove());
  document.body.append(dialog);
  dialog.showModal();
  return dialog;
}

async function share() {
  const said = make('p', { textContent: 'กำลังสร้างลิงก์…' });
  const field = make('input', { readOnly: true, hidden: true, ariaLabel: 'ลิงก์สำหรับแชร์' });
  box('แชร์', said, field);
  try {
    const what = offered?.();
    if (!what) throw new Error('ยังไม่มีอะไรให้แชร์');
    field.value = new URL(await linkTo(what), location.href).href;
    field.hidden = false;
    field.select();
    said.textContent = 'ส่งลิงก์นี้ให้คนในทีมได้';
  } catch (error) {
    said.textContent = `แชร์ไม่ได้: ${error.message}`;
  }
}

function report() {
  const text = make('textarea', { rows: 5, maxLength: 4000, ariaLabel: 'ปัญหาที่พบ' });
  const said = make('p', { role: 'status' });
  const ok = make('button', { type: 'button', textContent: 'ส่ง', className: 'primary' });
  ok.onclick = async () => {
    ok.disabled = true;
    try {
      // With what is on the page, when there is something, so that the reader sees the same thing.
      const what = offered?.();
      const link = what ? await linkTo(what) : here();
      await send('/api/reports', { page: here(), message: text.value, link });
      said.textContent = 'ส่งแล้ว ขอบคุณ';
    } catch (error) {
      said.textContent = `ส่งไม่ได้: ${error.message}`;
      ok.disabled = false;
    }
  };
  box('แจ้งปัญหา', text, said, ok);
  text.focus();
}

const shareButton = make('button', { type: 'button', textContent: 'แชร์', hidden: true, onclick: share });
const bar = make('span', { className: 'team-bar' }, shareButton,
  make('button', { type: 'button', textContent: 'แจ้งปัญหา', onclick: report }));
if (may('gm')) bar.append(make('a', { href: 'reports.html', textContent: 'รายการปัญหา' }));
document.querySelector('nav.modes')?.after(bar);
