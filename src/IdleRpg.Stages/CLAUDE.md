# node: stage

## หน้าที่
ศัตรู ด่าน ระลอก แคมเปญ ปาร์ตี้

## ไฟล์ที่เป็นเจ้าของ
- `src/IdleRpg.Stages/`
- `data/definitions/stages/`, `data/balance/stages/`, `data/content/stages/`
- `tests/IdleRpg.Stages.Tests/`, `docs/stages/`

## ห้ามแตะ
- `src/IdleRpg.Core`, `Character`, `Web`, `Sim`

## สัญญากับ node อื่น
- รับ: ยูนิตผู้เล่นเป็น `UnitSpec` และฟังก์ชันรันไฟต์ `Func<BattleInput, BattleResult>`
- ให้: `StageFactory` สร้าง `BattleInput`, `StageRunner` เดินด่านต่อเนื่อง
- ห้ามเรียก `BattleEngine` ตรงๆ

## เอกสารที่ต้องอ่าน
- `docs/stages/06-enemies-stages.md`

## คำสั่ง
```
dotnet build src/IdleRpg.Stages -c Release
dotnet test tests/IdleRpg.Stages.Tests -c Release
```

## ข้อผิดพลาดที่พบบ่อย
- ค่าของ preset `single` กระทบ `gate` มาก (hp 650 ทำให้ไม่ผ่าน 1 ข้อ ยอมรับไว้)
- เป้าปัจจุบัน: ด่านเฉลี่ยของ 5 preset ห่างกันไม่เกิน 2 ในแต่ละ level วัดด้วย `balance`
- ศัตรูไม่ระบุช่องเกิดจะสุ่มจาก seed ห้ามใช้แหล่งสุ่มอื่น
