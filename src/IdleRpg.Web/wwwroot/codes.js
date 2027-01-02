// A whole build as a code to send, and a code or a report's build number taken in (task 52).
const $ = (id) => document.getElementById(id);

const make = (tag, props = {}, ...children) => {
  const node = Object.assign(document.createElement(tag), props);
  node.append(...children);
  return node;
};

async function send(path, body) {
  const response = await fetch(path, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) });
  const answer = await response.json().catch(() => ({}));
  if (!response.ok) throw new Error(answer.error ?? response.statusText);
  return answer;
}

function box(title, ...children) {
  const dialog = make('dialog', { className: 'team-box' }, make('h3', { textContent: title }), ...children);
  dialog.addEventListener('close', () => dialog.remove());
  document.body.append(dialog);
  dialog.showModal();
  return dialog;
}

const shut = (words) => make('button', { type: 'button', textContent: words, onclick: (e) => e.target.closest('dialog').close() });

async function copy(build) {
  const said = make('p', { role: 'status', textContent: 'กำลังสร้างโค้ด…' });
  const field = make('textarea', { readOnly: true, rows: 5, hidden: true, ariaLabel: 'โค้ด build' });
  box('โค้ด build', said, field, shut('ปิด'));
  try {
    const { code } = await send('/api/build-code/make', { build });
    field.value = code;
    field.hidden = false;
    field.select();
    // Not every address may write to the clipboard; the words say which happened.
    const copied = await navigator.clipboard?.writeText(code).then(() => true, () => false);
    said.textContent = copied ? 'คัดลอกแล้ว ส่งให้ใครก็ได้ในทีม' : 'เลือกโค้ดไว้แล้ว กดคัดลอกเอง';
  } catch (error) {
    said.textContent = `สร้างโค้ดไม่ได้: ${error.message}`;
  }
}

// Shows what is in a code before anything changes; the build in hand is left alone until it is chosen.
async function paste(code, apply) {
  const said = make('p', { role: 'status', textContent: 'กำลังอ่านโค้ด…' });
  const inside = make('div');
  const use = make('button', { type: 'button', textContent: 'ใช้ build นี้', className: 'primary', hidden: true });
  const dialog = box('ตัวอย่างก่อนใส่', said, inside, make('div', { className: 'comment-acts' }, use, shut('ยกเลิก')));
  try {
    const answer = await send('/api/build-code/read', { code });
    const canonical = JSON.parse(answer.json);
    if (canonical.skills) throw new Error('build นี้ระบุเลเวลสกิลโดยตรง (build สำหรับทดสอบ) หน้านี้ใช้ไม่ได้');
    said.textContent = `${canonical.name ?? 'ไม่มีชื่อ'} · ${answer.classes.map((c) => `${c.id} ${c.level}`).join(' / ')}`;
    if (answer.problems.length) {
      inside.append(make('p', { textContent: 'ส่วนที่ใช้ไม่ได้กับข้อมูลตอนนี้ (ใส่ได้ แล้วแก้ในหน้านี้):' }),
        make('ul', {}, ...answer.problems.map((p) => make('li', { textContent: p }))));
    }
    use.hidden = false;
    use.onclick = async () => {
      use.disabled = true;
      try {
        await apply(canonical);
        dialog.close();
      } catch (error) {
        said.textContent = `ใส่ไม่ได้: ${error.message}`;
      }
    };
  } catch (error) {
    said.textContent = error.message;
  }
}

export function buildCodes({ current, apply }) {
  $('copyCode').addEventListener('click', () => copy(current()));
  const field = $('pasteCode');
  const take = () => {
    const code = field.value.trim();
    field.value = '';
    if (code) paste(code, apply);
  };
  field.addEventListener('paste', () => setTimeout(take));
  field.addEventListener('keydown', (e) => { if (e.key === 'Enter') { e.preventDefault(); take(); } });
}
