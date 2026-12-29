// The problems the team reported. What someone wrote is only ever put down as text.
const list = document.getElementById('list');
const said = document.getElementById('said');

// A link is followed only when it stays on this site.
const inside = (link) => /^[a-z]+\.html(\?[a-z0-9=&-]*)?$/.test(link);

function line(report) {
  const item = document.createElement('li');
  item.className = report.closedAt ? 'closed' : '';
  const text = (tag, words) => {
    const node = document.createElement(tag);
    node.textContent = words;
    item.append(node);
    return node;
  };
  text('b', `${report.at} · ${report.by} · ${report.page}`);
  text('p', report.message);
  text('small', `โค้ด ${report.codeVersion} · ข้อมูล ${report.dataVersion.slice(0, 12)}`);
  if (inside(report.link)) text('a', 'เปิดดู').href = report.link;
  else text('span', report.link);
  if (report.closedAt) {
    text('small', `ปิดโดย ${report.closedBy} (${report.closedAt})`);
  } else {
    text('button', 'ปิดเรื่อง').onclick = async () => {
      const response = await fetch(`/api/reports/${report.id}/close`, { method: 'POST' });
      if (response.ok) load();
      else said.textContent = (await response.json().catch(() => ({}))).error ?? 'ปิดไม่ได้';
    };
  }
  return item;
}

async function load() {
  const response = await fetch('/api/reports');
  const answer = await response.json().catch(() => ({}));
  if (!response.ok) {
    said.textContent = answer.error ?? 'เปิดไม่ได้';
    return;
  }
  said.textContent = answer.length ? '' : 'ยังไม่มีปัญหาที่แจ้งไว้';
  list.replaceChildren(...answer.map(line));
}

load();
