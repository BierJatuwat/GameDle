# node: ui – หน้าดูการสู้แบบ 3D

เสิร์ฟที่ `/play/` ของเว็บเดิม วาดจาก event log ของ server เท่านั้น **ห้ามคำนวณกติกาหรือดาเมจซ้ำ**

## ชั้นและทิศทางการอ้างอิง (มี lint และ test บังคับ)
| ชั้น | หน้าที่ | ห้ามอ้าง |
|---|---|---|
| `src/replay/` | event → สถานะ ณ เวลาใดๆ | Babylon, Angular, `scene/`, `ui/` |
| `src/scene/` | สถานะ → ฉาก 3D | Angular, `ui/` |
| `src/ui/` | หน้าต่าง ปุ่ม | – |

## คำสั่ง (ต้องมี Node ตาม `.nvmrc`)
```
npm ci
npm start          # หน้าพัฒนา ส่ง /api ไป localhost:5228 (ต้องเปิดเว็บ .NET ไว้)
npm run build      # ออกที่ src/IdleRpg.Web/wwwroot/play/ (ไม่ commit)
npm run lint
npm test
node tools/check-in-chrome.mjs <โฟลเดอร์ภาพ>   # ลองสามไฟต์ใน Chrome จริง (เปิดเว็บ .NET และ build แล้ว)
```

## เอฟเฟกต์สกิล (งาน 36)
มาตรฐาน 5 ข้อ ทุกสกิลต้องผ่านครบ ตัวอย่างระดับคุณภาพคือ `docs/ui/effect-standard.html`
1. มีสามจังหวะ: ง้าง → โดน → จาง
2. ดูออกโดยไม่อ่านชื่อ: ใครทำ ไปทางไหน โดนช่องไหน ได้ผลอะไร
3. มีเอกลักษณ์ของตัวเอง ไม่ใช่ท่าอื่นเปลี่ยนสีหรือขนาด
4. รายละเอียดเท่าตัวอย่าง: แสง อนุภาค พื้นเปลี่ยน เป้ามีปฏิกิริยา
5. ไม่บังตัวละคร แม้ออกพร้อมกันหลายท่า

### เพิ่มสคริปต์ของสกิล
เพิ่มใน `public/skill-scripts.json` ใต้ `skills.<id>` ไม่ต้องแก้โค้ดถ้าใช้ชิ้นส่วนที่มี
- ส่วน: `any` หรือ `melee` + `ranged`, `area` (พื้นที่ค้าง), `ripple` (ms ต่อช่องที่ห่างออกไป)
- ขั้น: `p` ชิ้นส่วน, `on` ที่วาง (`caster` `land` `target` `targets` `cells` `center` `end` `chain`),
  `at` ms เทียบจังหวะโดน (ติดลบคือง้าง ถูกย่อเมื่อที่ว่างไม่พอ), `ms` ความยาว,
  เลือกใส่ `stagger` `spread` `size` `count` `color`
- ท่าช่วยห้ามใช้ `slash` `stab` `cross` (test บังคับ)
- สีตามธาตุ (`public/effects.json`) ไม่มีธาตุใช้สีคลาส ห้ามเขียนค่าสีในโค้ด

### ชิ้นส่วน (`src/replay/kit/pieces.ts`)
- ตัวละคร: `crouch` `raise` `lunge` `flinch` `vanish` `arrive`
- รอยฟันและแทง: `slash` `cross` `stab`
- พื้นและแรงกระแทก: `crack` `debris` `dust` `smoke` `wave` `dome` `shards` `scorch`
- ของพุ่ง: `flask` `bolt` `arrow` `skyward` `rain` `shade` `pierce` `lightning`
- ไฟและแสง: `flames` `blast` `pillar` `gather` `flash` `shake` `sparkle`
- พื้นที่ค้างและเงา: `cloud` `shadow` `ghosts`
- เพลง ช่วย และรักษา: `notes` `orbit` `rise` `rune` `fervor` `shell` `up` `down`

### ตรวจด้วยตา
`/play/?view=effects` แล้ว `node tools/capture-skills.mjs <โฟลเดอร์> <skill[:weapon[:ms,...]]>` และเปิดดูภาพจริง
`window.hexbound.seek(skill, ms)` ในหน้านั้นหยุดที่จังหวะที่ต้องการ

## ข้อระวัง
- `dotnet build` และ `dotnet test` ต้องผ่านบนเครื่องที่ไม่มี Node
- ห้ามโหลดอะไรจากอินเทอร์เน็ตตอนรัน ทุกอย่างมาจากเครื่อง
- ห้ามใช้ชื่อโฟลเดอร์ `log`, `logs`, `bin`, `obj`, `debug`, `release` (`.gitignore` ตัดทิ้งเงียบๆ)
- `test/fixtures/` คือไฟต์จริงที่อัดจาก API: `node tools/record-fixtures.mjs`
- import จาก Babylon เฉพาะไฟล์ที่ใช้ (`@babylonjs/core/Engines/engine`) ไม่ import จาก `@babylonjs/core`
