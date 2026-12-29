// How each enemy looks and what the player should know about it. Words only: what an enemy does
// comes from its data, and the replay only draws the events.

export const ENEMIES = {
  grunt: { label: 'Grunt', shape: 'square', mark: '■', fill: '#8f4518', stroke: '#d9a36a', about: 'ประชิด ตีตัวใกล้สุด' },
  archer: { label: 'Archer', shape: 'triangle', mark: '▲', fill: '#6f6016', stroke: '#cdb96a', about: 'ยิงไกล 4 ช่อง ถอยรักษาระยะ เปราะ' },
  skirmisher: { label: 'Skirmisher', shape: 'diamond', mark: '◆', fill: '#1f6470', stroke: '#86b9c0', about: 'หลบเก่ง เปราะ' },
  shieldbearer: { label: 'Shieldbearer', shape: 'shield', mark: '⬟', fill: '#4f5661', stroke: '#b9bcc0', about: 'เกราะหนา ไม่มีต้านเวท เดินช้า' },
  shaman: { label: 'Shaman', shape: 'cross', mark: '✚', fill: '#86284a', stroke: '#d59aaf', about: 'ยืนหลัง ฮีลพวกที่เจ็บ ขัดการร่ายได้' },
  assassin: { label: 'Assassin', shape: 'dagger', mark: '▼', fill: '#8f2420', stroke: '#dc9a90', about: 'ข้ามแนวหน้าไปหาตัวหลังสุด ตีแรง' },
  brute: { label: 'Brute', shape: 'hex', mark: '⬢', fill: '#54409a', stroke: '#b9aee0', boss: true, about: 'บอส ร่าย Slam' },
  scorcher: { label: 'Scorcher', shape: 'hex', mark: '⬢', fill: '#6d3078', stroke: '#cf9fd8', boss: true, about: 'บอส ทิ้งพื้นไฟ' },
};

/** What tends to beat each kind of stage. */
export const PRESET_HINTS = {
  swarm: 'ฝูงใหญ่ สกิลพื้นที่คุ้มมาก',
  pack: 'หลายตัว สกิลพื้นที่ช่วยได้',
  squad: 'สมดุล ใช้เป็นตัวเทียบ',
  duo: 'สองตัวตีหนัก การคุมและดาเมจเป้าเดี่ยวช่วยได้',
  single: 'บอส Slam ขัดหรือหลบให้ได้',
  hazard: 'บอสทิ้งพื้นไฟ ท่าย้ายช่องช่วยได้',
  archers: 'มีนักธนูแนวหลัง เข้าหาให้ถึงหรือยิงสู้',
  dodgers: 'หลบเก่งทั้งฝูง ความแม่น (DEX) ช่วยได้',
  shieldwall: 'เกราะหนาแต่ไม่มีต้านเวท ดาเมจ M ได้เปรียบ',
  ritual: 'หมอผีฮีลพวก ขัดการร่ายหรือฆ่าให้ทัน',
  ambush: 'นักฆ่ากระโดดใส่ตัวหลังสุด กันด้วยตัวคุ้มกันหรือ Interceptor',
  warband: 'ครบทุกชนิด ต้องมีทั้งแนวหน้า การคุม และดาเมจ',
};

/** Skills that help their own side, drawn green instead of red. */
export const FRIENDLY_SKILLS = ['mend'];

/** The corners of a shape, around its middle and about 1 from it. */
export const SHAPES = {
  square: [[-1, -1], [1, -1], [1, 1], [-1, 1]].map(([a, b]) => [a * 0.8, b * 0.8]),
  triangle: [[0, -1.15], [1.1, 0.85], [-1.1, 0.85]],
  diamond: [[0, -1.2], [1.05, 0], [0, 1.2], [-1.05, 0]],
  shield: [[-1, -0.95], [1, -0.95], [1, 0.25], [0, 1.2], [-1, 0.25]],
  cross: [[-0.45, -1.15], [0.45, -1.15], [0.45, -0.45], [1.15, -0.45], [1.15, 0.45], [0.45, 0.45],
    [0.45, 1.15], [-0.45, 1.15], [-0.45, 0.45], [-1.15, 0.45], [-1.15, -0.45], [-0.45, -0.45]],
  dagger: [[-1.1, -0.85], [1.1, -0.85], [0, 1.15]],
  hex: [0, 1, 2, 3, 4, 5].map((i) => [Math.cos((Math.PI / 180) * (60 * i - 30)), Math.sin((Math.PI / 180) * (60 * i - 30))]),
};

export function enemyPath(ctx, shape, x, y, r) {
  ctx.beginPath();
  for (const [a, b] of SHAPES[shape]) ctx.lineTo(x + a * r, y + b * r);
  ctx.closePath();
}
