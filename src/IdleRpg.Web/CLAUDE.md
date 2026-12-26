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

## ข้อผิดพลาดที่พบบ่อย
- เว็บที่เปิดค้างไว้ล็อกไฟล์ Debug ให้ build ด้วย `-c Release`
- trigger หรือ stat ใหม่ต้องเพิ่มคำอธิบายใน `SkillText.cs`
- เปลี่ยนคลาสหรือลดแต้มแล้วต้องขึ้นเตือน ห้ามทำให้ของหายเงียบๆ
