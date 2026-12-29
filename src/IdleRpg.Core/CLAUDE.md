# node: engine

## หน้าที่
กติกาต่อสู้ สนาม การเดิน การใช้สกิล สถานะ บัฟ gauge การสุ่ม และ event log

## ไฟล์ที่เป็นเจ้าของ
- `src/IdleRpg.Core/`
- `data/definitions/engine/`, `data/balance/engine/`
- `tests/IdleRpg.Engine.Tests/`, `docs/engine/`

## ห้ามแตะ
- `src/IdleRpg.Character`, `Stages`, `Items`, `Sim`, `Web`
- type ใน contracts โดยไม่แยก PR

## สัญญากับ node อื่น
- รับ: `BattleInput` (ยูนิต ค่า สกิล gauge seed)
- ให้: `BattleEngine.Run` คืน `BattleResult` และ event, `EventLogSerializer`
- ไม่รู้จัก build หรือด่าน ได้แค่ยูนิตที่ประกอบแล้ว

## เอกสารที่ต้องอ่าน
- `docs/shared/08-tags.md` เมื่อเกี่ยวกับ tag หรือเหตุการณ์
- `docs/engine/02-combat-rules.md`
- `docs/shared/07-decisions.md`

## คำสั่ง
```
dotnet build src/IdleRpg.Core -c Release
dotnet test tests/IdleRpg.Engine.Tests -c Release
dotnet test tests/IdleRpg.Integration.Tests -c Release
```

## ข้อผิดพลาดที่พบบ่อย
- วนลูป `Dictionary`/`HashSet` ที่ลำดับมีผล ทำให้ผลไม่ซ้ำ
- จังหวะของ trigger สำคัญ เช่น `attacked` ยิงหลังดาเมจโดยตรง, `meleeEvade` เฉพาะศัตรูช่องติดกันและตัวเองยังขยับได้
- เป้าที่เดินไปไม่ถึงต้องเปลี่ยนเป็นตัวในระยะ (`docs/engine/02` ข้อ 6) ทางเดินใหม่ที่ใช้ `Approach` ต้องผ่านกฎนี้ด้วย
- effect ที่ไม่มี handler จะถูกข้ามเงียบๆ
- ทางเดินที่จำไว้ผูกกับ `Board.Version` ของที่เปลี่ยนว่าช่องไหนว่างต้องผ่าน `TryOccupy`/`Release` เท่านั้น และห้ามจำทางที่ขึ้นกับพื้นอันตราย
- เปลี่ยนกติกาแล้ว `snapshot` ต้องต่าง ถ้าไม่ได้ตั้งใจเปลี่ยน hash ต้องเหมือนเดิม
