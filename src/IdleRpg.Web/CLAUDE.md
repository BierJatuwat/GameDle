# node: ui

## หน้าที่
API และหน้าเว็บ replay กับหน้าจัด build สำหรับทดสอบ

## ไฟล์ที่เป็นเจ้าของ
- `src/IdleRpg.Web/`
- `tests/IdleRpg.Ui.Tests/`

## ห้ามแตะ
- กติกา ข้อมูล และตัวเลขของ node อื่น ห้ามคำนวณกติกาซ้ำในหน้าเว็บ

## สัญญากับ node อื่น
- รับ: `GameData`, `BuildValidator`, `UnitFactory`, `BattleEngine`
- ไม่มีใครอ้างโปรเจกต์นี้ (ยกเว้น test)

## เอกสารที่ต้องอ่าน
- `docs/character/03-progression.md` เมื่อแก้หน้าจัด build

## คำสั่ง
```
dotnet run --project src/IdleRpg.Web
dotnet test tests/IdleRpg.Ui.Tests -c Release
```

## หน้า Replay (`wwwroot/index.html`)
- `app.js` หน้าและกระดาน 2D, `replay-clock.js` นาฬิกาตัวเดียวของทั้งสองแบบ, `view3d.js` โหลดกระดาน 3D และกลับ 2D เมื่อใช้ไม่ได้
- เลือก 2D อยู่ต้องไม่โหลดอะไรจาก `play/` และ 2D ต้องใช้ได้เสมอแม้ไม่ได้ build 3D
- `showcase.json` ไฟต์ในกลุ่ม "ตัวอย่างเอฟเฟกต์" เป็นข้อมูลของหน้าเว็บ ไม่ใช่ `test-builds.json` สกิลใน `skills` ต้องออกจริงในไฟต์ (มี test)
  ถ้าปรับสมดุลแล้ว test นี้ล้ม ให้เปลี่ยน stage, preset หรือ seed ของไฟต์นั้น
  ส่วน `acts` คือสิ่งที่ไอเทมหรือชุดต้องปล่อยจริงในไฟต์ (ชื่อตาม `autoCast`)
- `/api/item-demo` ไฟต์ที่ไอเทมทำงานแน่นอน (`ItemDemo.cs`) ห้ามแก้โอกาสหรือตัวเลขของไอเทมเพื่อให้ออก
- `enemies.js` และ `names.js` ใช้ร่วมกับกระดาน 3D แก้แล้วต้อง build ใน `client/`
- `?stats=1` แสดงความเร็วการวาด และเปิด `window.hexbound` ให้ `client/tools/check-in-chrome.mjs`

## แผงสูตรและหน้าสร้างไอเทม (งาน 40)
- `formula.js` แผงสูตร ใช้ทั้งหน้าจัด build และแท็บไอเทม ตัวเลขทุกตัวมาจาก `/api/items/preview` ห้ามมีสูตรดาเมจหรือเกราะใน JavaScript
- `maker.js` แท็บไอเทมในหน้า GM, `ItemWorkshop` กติกาของหน้า, `ItemStore` เป็นที่เดียวที่รู้ชื่อไฟล์ `items.json`/`items.csv`
- `LiveGame` อ่านข้อมูลใหม่หลังใช้จริง route ใหม่ต้องใช้ `live.Now` ไม่เก็บของจาก `GameData` ไว้ข้ามคำขอ
- เปิดแก้: `--gm --content <data/content/stages ของ repo> [--as ชื่อ]`

## โหมดทีม (งาน 41)
- เปิดด้วย `--team <team.json>` ไม่ใส่ = เครื่องตัวเองเหมือนเดิม ตัวอย่างค่าปลอมอยู่ที่ `team.example.json` ค่าจริงห้ามเข้า repo
- route ใหม่ที่ไม่ใช่การอ่านต้องมี `.Needs(Role.…)` และเพิ่มในตารางของ `TeamTests` ไม่อย่างนั้น test ล้มและ server ปฏิเสธ
- เชื่อตัวตนจาก JWT (`Cf-Access-Jwt-Assertion`) เท่านั้น ห้ามอ่าน email จาก header อื่น
- `deploy/` เป็นของ node นี้ สคริปต์ `.ps1` ต้องเป็น UTF-8 มี BOM และ `update.ps1` ห้าม push

## สั่งรันค้นหา build (งาน 45)
- `Balance/BalanceRuns.cs` คิว ทีละงาน `Balance/SimProcess.cs` เปิด `IdleRpg.Sim` เป็นโปรแกรมแยก ห้ามรันการค้นหาใน process ของเว็บ
- ค่าจากผู้ใช้ต้องอยู่ในรายการที่กำหนด และส่งเป็น argument ทีละตัว ห้ามต่อเป็นข้อความคำสั่ง
- ที่เก็บอยู่นอก repo (`--balance <dir>` ไม่ใส่ = โฟลเดอร์ข้อมูลของผู้ใช้เครื่อง) test ที่เรียก route นี้ต้องใส่ `--balance`
- เว็บไม่คำนวณคะแนนหรืออันดับ ต้องการค่าเพิ่มให้แก้ที่ตัวจำลอง

## สีของทุกหน้า (งาน 38)
- เขียนค่าสีได้เฉพาะตัวแปรบนสุดของ `style.css` และสีศัตรูใน `enemies.js` (มี test ใน `client/`) กระดาน 2D อ่านจากตัวแปรชุดเดียวกันผ่าน `paint('ชื่อ')`
- ตัวอักษรต้องตัดกับพื้นอย่างน้อย 4.5 ต่อ 1 ตรวจด้วย `client/tools/check-mood.mjs`

## ข้อผิดพลาดที่พบบ่อย
- เว็บที่เปิดค้างไว้ล็อกไฟล์ Debug ให้ build ด้วย `-c Release`
- trigger หรือ stat ใหม่ต้องเพิ่มคำอธิบายใน `SkillText.cs`
- เปลี่ยนคลาสหรือลดแต้มแล้วต้องขึ้นเตือน ห้ามทำให้ของหายเงียบๆ
- ไฟล์ของคิวและผลรันแตะได้เฉพาะใน `Balance/` (test ยกเว้นโฟลเดอร์นี้โฟลเดอร์เดียว) endpoint ขอผ่าน `BalanceRuns`
- `GET .../builds/{name}?companion=` ให้ build ของรอบพร้อมคู่หูที่กระดานระบุ `GET /api/balance/compare` ใช้ `ResultsCompare` ของตัวจำลอง

## แดชบอร์ด balance (งาน 45)
- อยู่ที่ `/play/?view=balance` โค้ดใน `client/src/app/balance/` เปิดจากเมนูของทุกหน้า
- ลิงก์ "ดูไฟต์" และ "เปิดในหน้าจัด build" ใช้ `?run=&build=&companion=` ซึ่ง `team.js` อ่านทางเดียวกับลิงก์แชร์
