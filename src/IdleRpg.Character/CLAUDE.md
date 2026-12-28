# node: character

## หน้าที่
คลาส tree แต้ม เพดาน awake ขั้นอาชีพ คู่หู stat เลเวล การตรวจ build และแปลงเป็นยูนิต

## ไฟล์ที่เป็นเจ้าของ
- `src/IdleRpg.Character/`
- `data/definitions/character/`, `data/balance/character/`
- `tests/IdleRpg.Character.Tests/`, `docs/character/`

## ห้ามแตะ
- กติการะหว่างสู้ (engine) แม้จะเป็นของสกิลคลาส ให้ขอ node engine
- `src/IdleRpg.Core`, `Stages`, `Web`, `Sim`

## สัญญากับ node อื่น
- รับ: `CharacterBuild` และนิยามจาก contracts
- ให้: `UnitFactory` คืน `UnitSpec`, `BuildValidator` เป็นแหล่งกฎเดียวของ build, `Progression`

## เอกสารที่ต้องอ่าน
- `docs/shared/08-tags.md` เมื่อเกี่ยวกับ tag หรือเหตุการณ์
- `docs/character/03-progression.md`, `docs/character/04-classes.md`
- `docs/shared/05-data-schema.md`

## คำสั่ง
```
dotnet build src/IdleRpg.Character -c Release
dotnet test tests/IdleRpg.Character.Tests -c Release
dotnet test tests/IdleRpg.Integration.Tests -c Release
```

## ข้อผิดพลาดที่พบบ่อย
- สกิลร่วมอยู่ใน `shared.json` และ `shared.csv` มีรายการเดียวแต่หลายคลาส
- สกิลใหม่ต้องมีทั้งนิยาม (พร้อม `order`) และแถว CSV ครบทุกค่า
- test ของกลไกอ่าน `tests/fixtures/` ไม่ใช่ `data/`: สกิลใหม่ต้องเพิ่มลง fixtures ด้วย และ test ที่นับจำนวนสกิลจะต้องปรับ
- Sleep และ Hold Person ปรับแล้วในงาน 29 ผลล่าสุดอยู่ใน `docs/balance/enemies-29.md`
- ห้ามซ่อมหรือลบแต้มของผู้เล่นเงียบๆ เมื่อ build ผิดกฎ ให้รายงาน error
