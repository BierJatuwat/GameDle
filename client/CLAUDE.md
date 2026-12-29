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

## ข้อระวัง
- `dotnet build` และ `dotnet test` ต้องผ่านบนเครื่องที่ไม่มี Node
- ห้ามโหลดอะไรจากอินเทอร์เน็ตตอนรัน ทุกอย่างมาจากเครื่อง
- ห้ามใช้ชื่อโฟลเดอร์ `log`, `logs`, `bin`, `obj`, `debug`, `release` (`.gitignore` ตัดทิ้งเงียบๆ)
- `test/fixtures/` คือไฟต์จริงที่อัดจาก API: `node tools/record-fixtures.mjs`
- import จาก Babylon เฉพาะไฟล์ที่ใช้ (`@babylonjs/core/Engines/engine`) ไม่ import จาก `@babylonjs/core`
