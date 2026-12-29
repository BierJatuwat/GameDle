// Who is using the page. Outside team mode there is one person and nothing is held back.
export const me = await fetch('/api/me').then((r) => r.json()).catch(() => ({ team: false }));

const ORDER = ['tester', 'gm', 'owner'];

export const may = (role) => !me.team || ORDER.indexOf(me.role) >= ORDER.indexOf(role);

// Said on a button that is off because of the role.
export const why = (role) => (may(role) ? '' : `ต้องมีสิทธิ์ ${role} ขึ้นไป (คุณเป็น ${me.role})`);

const nav = document.querySelector('nav.modes');
if (me.team && nav) {
  const badge = document.createElement('span');
  badge.className = 'who';
  badge.textContent = `${me.email || me.name} · ${me.role}`;
  nav.after(badge);
}

// Which code and data this is, for telling apart what was seen before an update from after.
if (me.team) {
  const version = document.createElement('small');
  version.className = 'version-corner';
  version.textContent = `โค้ด ${me.code} · ข้อมูล ${me.data.slice(0, 12)}`;
  document.body.append(version);
}
