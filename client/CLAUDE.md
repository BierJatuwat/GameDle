# node: ui – กระดานการสู้แบบ 3D

วาดจาก event log ของ server เท่านั้น **ห้ามคำนวณกติกาหรือดาเมจซ้ำ** ของที่ build ออกมามีสองอย่าง อยู่ที่ `/play/` ของเว็บเดิม
- `board.js` กระดาน 3D ที่หน้าไหนก็เรียกได้ ไม่มี Angular หน้า Replay (`index.html`) ใช้ตัวนี้
- หน้าดูเอฟเฟกต์ทีละสกิล `/play/?view=effects` (Angular) ใช้โค้ดกระดานชุดเดียวกัน `/play/` เฉยๆ พาไปหน้า Replay

## แดชบอร์ด balance (งาน 45) `src/app/balance/`
- **แสดงอย่างเดียว** คะแนน อันดับ และส่วนต่างทุกตัวมาจากไฟล์ผลหรือจากเว็บ ต้องการค่าใหม่ให้ตัวจำลองคำนวณ
- ทุกที่ที่มีอันดับเขียนว่า "แรงที่สุดที่หาเจอ" ข้อความจากไฟล์ผลแสดงเป็นข้อความเท่านั้น (tooltip ของกราฟใช้ `richText`)
- แท็บ "ลองปรับไอเทม" (งาน 46) คือ `whatif.component.ts` ค่าเฉลี่ย คำตัดสิน และประโยคสรุปมาจาก `whatif.json`
- `model.ts` เลือกข้อมูล `charts.ts` กราฟ (ECharts นำเข้าเฉพาะชิ้นที่ใช้) โหลดเมื่อเปิดหน้านี้เท่านั้น
- สีมาจาก `wwwroot/style.css` ทุกกราฟมีตัวเลขเป็นตาราง สีของแต่ละชุดตัดสินที่ `colours.ts` ที่เดียว กราฟหลายชุดอยู่ใน `series.ts`
- แท็บ "สร้างกราฟ" (งาน 48): `builder.ts` เลือกและรวมค่า (`aggregate` ที่เดียว) `builder.component.ts` หน้า ตรวจใน Chrome ด้วย `node tools/check-builder.mjs <โฟลเดอร์ภาพ> <server>` (เปิดเว็บที่มีผลรันและ `--balance` ชั่วคราว เพราะบันทึกและลบกราฟจริง)
- test ใช้ `test/balance/results.json` ตัดจากผลจริงด้วย `tools/trim-results.mjs` (รูปแบบผลเปลี่ยนต้องตัดใหม่)

## โมดูลกระดาน (`src/ui/board.ts`)
```
const { createBoard } = await import('/play/board.js');
const board = await createBoard(กล่อง, { lost });       // ไฟล์ข้อมูลและโมเดลหาจากที่อยู่ของ board.js เอง
await board.show(fight, skillNames);                     // false ถ้ามีไฟต์ใหม่กว่ามาแทนระหว่างโหลด
board.draw(t);                                           // เรียกทุกเฟรม t อยู่ในช่วง board.start ถึง board.end
board.dispose();                                         // คืนทุกอย่าง
```
- **ไม่มีนาฬิกาของตัวเอง** ผู้เรียกเป็นคนบอกเวลา
- ใช้ไม่ได้จะโยน `BoardError` ที่มี `trouble`: `webgl` `fight` `model` `data` ส่วนภาพหลุดกลางคันเรียก `lost`
- CSS อยู่ใน shadow root (`src/scene/look.ts`) ไม่กระทบหน้าที่เรียก และหน้าที่เรียกไม่กระทบมัน
- รูปทรง (`enemies.js`) และชื่อสกิล (`names.js`) มาจาก `src/IdleRpg.Web/wwwroot/` แหล่งเดียวกับ 2D แก้แล้วต้อง build ใหม่ ส่วนหน้าตาของศัตรู คู่หู อาวุธอ่านจาก `/api/looks` ตอนเปิด (งาน 48)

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
npm run build      # ออกที่ src/IdleRpg.Web/wwwroot/play/ (ไม่ commit) ทั้งหน้าดูเอฟเฟกต์และ board.js
npm run build:board   # เฉพาะ board.js หลังเคย build เต็มแล้ว
npm run lint
npm test
node tools/check-in-chrome.mjs <โฟลเดอร์ภาพ>   # ตรวจหน้า Replay ทั้ง 2D และ 3D ใน Chrome จริง ราวหนึ่งนาที (เปิดเว็บ .NET และ build แล้ว)
```

## สีของหน้ารอบกระดาน (งาน 48)
- หน้าดูเอฟเฟกต์และแดชบอร์ดใช้ตัวแปรของ `style.css` (โหลดจาก `/style.css`) ส่วน `--ui-*` ของธีมใช้กับของในสนามเท่านั้น
- `tools/capture-arena.mjs` เทียบภาพสนามก่อน/หลัง, `tools/shoot-pages.mjs` ถ่ายทุกหน้าและตรวจล้นจอกับความต่างของตัวอักษร

## โทนมืดและธีม (งาน 38)
- ธีมที่ใช้คือ `crypt` เลือกที่เดียวใน `src/ui/theme.ts` ส่วน `tavern` เก็บไว้เป็นสกิน ต้องเปิดได้และผ่าน test เสมอ
- แสง เงา หมอก การปรับสี ผิวหิน ผิวโมเดล มาจาก `public/themes/<ธีม>/theme.json` ทุกธีมต้องมี key ครบเท่ากัน ห้ามเขียนสีหรือชื่อธีมในโค้ด
- ไฟล์: `mood.ts` แสง เงา bloom, `stone.ts` หิน, `haze.ts` ไฟ ควัน หมอก, `rim.ts` แสงขอบตัว, `noise.ts` ลายที่คำนวณได้เหมือนเดิมทุกครั้ง
- คุณภาพ 3 ระดับ (`src/ui/quality.ts`): สูง กลาง ประหยัด แบบอัตโนมัติลดเองเมื่อช้า ไม่เพิ่มกลับ ภาพเล็กใช้ไม่เกินระดับกลางและสว่างขึ้นตาม `grading.small`
- เปลี่ยนโมเดลตัวละคร: ปรับ `models` ในธีม (`shade` `rough` `rim` `rimPower`) แล้วรัน `check-mood.mjs` ดูค่าตัวละครเทียบพื้น
- `node tools/check-mood.mjs <โฟลเดอร์ภาพ>` ภาพย้อนเวลา 3 ระดับ, ตัวละครเทียบพื้น, ตัวอักษรทุกหน้า (ใส่ `THEME=<ไฟล์>` เพื่อลองธีมอื่น)
- `node tools/measure-swarm.mjs` เวลาต่อภาพของไฟต์เต็มกระดานทั้ง 3 ระดับ

## สิ่งที่ออกจากไอเทม (งาน 39)
- `src/replay/kit/items.ts` แปลง `autoCast` เป็นสคริปต์ของสกิลนั้น: เล็กลง มาช้ากว่าเล็กน้อย และตัดท่าของผู้ถือออก (รายชื่อ `OWN`) ท่าใหม่ที่ขยับผู้ใช้ต้องเพิ่มในรายชื่อนี้
- ห้ามเขียน id ของไอเทมหรือชุดในโค้ด (test สแกนทั้ง `src/` และไฟล์ที่ build)

## เอฟเฟกต์สกิล (งาน 36)
มาตรฐาน 6 ข้อ ทุกสกิลต้องผ่านครบ
- จังหวะและความชัด: ดูตาม `docs/ui/effect-standard.html`
- สีและผิว: ดูตามภาพใน `docs/ui/art-style/` ไม่ใช่สีใน effect-standard
1. มีสามจังหวะ: ง้าง → โดน → จาง
2. ดูออกโดยไม่อ่านชื่อ: ใครทำ ไปทางไหน โดนช่องไหน ได้ผลอะไร
3. มีเอกลักษณ์ของตัวเอง ไม่ใช่ท่าอื่นเปลี่ยนสีหรือขนาด
4. รายละเอียดเท่าตัวอย่าง: แสง อนุภาค พื้นเปลี่ยน เป้ามีปฏิกิริยา
5. ไม่บังตัวละคร แม้ออกพร้อมกันหลายท่า
6. เข้ากับโทนของเกม: มืดเป็นพื้น สกิลเป็นแสง สีหม่นนอกแกน (สว่างสุดไม่เกินครึ่งวินาที แล้วเหลือรอยมืด)

### เพิ่มสคริปต์ของสกิล
เพิ่มใน `public/skill-scripts.json` ใต้ `skills.<id>` ไม่ต้องแก้โค้ดถ้าใช้ชิ้นส่วนที่มี
- ส่วน: `any` หรือ `melee` + `ranged`, `area` (พื้นที่ค้าง), `ripple` (ms ต่อช่องที่ห่างออกไป)
- ขั้น: `p` ชิ้นส่วน, `on` ที่วาง (`caster` `land` `target` `targets` `cells` `center` `end` `chain`),
  `at` ms เทียบจังหวะโดน (ติดลบคือง้าง ถูกย่อเมื่อที่ว่างไม่พอ), `ms` ความยาว,
  เลือกใส่ `stagger` `spread` `size` `count` `color`
- `lasting` คือสิ่งที่ค้างบนตัวเป้าเท่าที่ผลติดจริง, `statuses` ตามสถานะ (ไหม้), `items` ตามชื่อใน log ของไอเทมหรือชุด
- `hits` วางหนึ่งชิ้นต่อดาเมจหนึ่งครั้ง ใช้เมื่อเป้าถูกสุ่มทีละครั้ง
- ท่าช่วยห้ามใช้ `slash` `stab` `cross` (test บังคับ)
- สีตามธาตุ (`public/effects.json`) ไม่มีธาตุใช้สีคลาส ห้ามเขียนค่าสีในโค้ด

### ชิ้นส่วน (`src/replay/kit/pieces.ts`)
- ตัวละคร: `crouch` `raise` `lunge` `flinch` `vanish` `arrive`
- รอยฟันและแทง: `slash` `cross` `stab`
- พื้นและแรงกระแทก: `crack` `debris` `dust` `smoke` `wave` `dome` `shards` `scorch`
- ของพุ่ง: `flask` `bolt` `arrow` `skyward` `rain` `shade` `pierce` `lightning`
- ไฟและแสง: `flames` `blast` `pillar` `gather` `flash` `shake` `sparkle`
- พื้นที่ค้างและเงา: `cloud` `shadow` `ghosts`
- ท่าอาวุธ (งาน 39): `sweep` `hew` `burst` `split` `bash` `dizzy` `slit` `sidle` `ribbon` ของพุ่ง: `knife` `gust` `ray`
- เวทและพร (งาน 39): `spew` `halo` `touch` `blight` `shower` `boom` `drizzle` `outline`
- ไอเทม (งาน 39): `glint` `flock` `feathers` `alight` `implode` `ash`
- เพลง ช่วย และรักษา: `notes` `orbit` `rise` `rune` `fervor` `shell` `up` `down`

- ชิ้นส่วนที่มีธาตุดู `f.nature`: ไฟเป็นเปลวฉีกมีควัน พิษและมรณะเป็นหมอกขุ่น ที่เหลือเป็นแสงขอบละลาย (`lick`)
- แสงสกิลที่ตกพื้นใช้ `draw.shine` (นิ่ง) ส่วน `draw.light` คือแสงวาบ ถูกจำกัด 3 ครั้งต่อวินาที มีโคมพร้อมกัน 3 ดวง
- `blend(สี, tints.soot, k)` ทำให้หม่น ใช้ `k` คงที่เท่านั้น เพราะเก็บผลไว้

### ตรวจด้วยตา
ไอเทมใช้ `/play/?view=effects&item=<id>` และ `window.hexbound.seekItem(id, ms)` สกิลใช้ `/play/?view=effects` แล้ว `node tools/capture-skills.mjs <โฟลเดอร์> <skill[:weapon[:ms,...]]>` และเปิดดูภาพจริง
`window.hexbound.seek(skill, ms)` ในหน้านั้นหยุดที่จังหวะที่ต้องการ

## ข้อระวัง
- `dotnet build` และ `dotnet test` ต้องผ่านบนเครื่องที่ไม่มี Node
- ห้ามโหลดอะไรจากอินเทอร์เน็ตตอนรัน ทุกอย่างมาจากเครื่อง
- ห้ามใช้ชื่อโฟลเดอร์ `log`, `logs`, `bin`, `obj`, `debug`, `release` (`.gitignore` ตัดทิ้งเงียบๆ)
- `test/fixtures/` คือไฟต์จริงที่อัดจาก API: `node tools/record-fixtures.mjs`
- import จาก Babylon เฉพาะไฟล์ที่ใช้ (`@babylonjs/core/Engines/engine`) ไม่ import จาก `@babylonjs/core`
