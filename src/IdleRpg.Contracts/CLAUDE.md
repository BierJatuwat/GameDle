# node: contracts

## หน้าที่
type และ interface ที่ใช้ข้าม node กับตัวโหลดข้อมูล (`IdleRpg.Data`)

## ไฟล์ที่เป็นเจ้าของ
- `src/IdleRpg.Contracts/`, `src/IdleRpg.Data/`, `src/Shared/`
- `tests/IdleRpg.Contracts.Tests/`, `tests/Shared/`

## ห้ามแตะ
- กติกาเกม (อยู่ node เจ้าของ)
- ตัวเลขใน `data/balance/`

## สัญญากับ node อื่น
- ให้ทุก node: type ของข้อมูล, `BattleInput`, event, `CharacterBuild`, `HexCell`, `Bp`, `Pcg32`
- ไม่รับอะไรจาก node อื่น ห้ามอ้างโปรเจกต์อื่น (Data อ้างแค่ Contracts)
- แก้ที่นี่ต้องแยก PR และให้เจ้าของ node ที่โดนผลเห็นด้วย

## เอกสารที่ต้องอ่าน
- `docs/shared/05-data-schema.md`, `docs/shared/07-decisions.md`

## คำสั่ง
```
dotnet build src/IdleRpg.Data -c Release
dotnet test tests/IdleRpg.Contracts.Tests -c Release
```

## ข้อผิดพลาดที่พบบ่อย
- เปลี่ยน type แล้ว event log เปลี่ยน: เทียบด้วย `snapshot` ก่อนและหลัง
- ชื่อผลของ gauge ใหม่ต้องเพิ่มใน `GaugeEffects.Names` และมี handler ใน engine
- เพิ่ม field ใหม่ในข้อมูล ต้องแก้ parser ด้วย ไม่งั้นจะได้ error "unknown field"
- ลำดับของสกิลมีผลกับการสุ่ม build ใช้ `order` อย่าเรียงใหม่เอง
