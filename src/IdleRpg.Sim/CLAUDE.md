# node: balance

## หน้าที่
ตัวเลขทั้งหมด เครื่องจำลอง gate รายงาน compare และ snapshot

## ไฟล์ที่เป็นเจ้าของ
- `src/IdleRpg.Sim/`
- `data/balance/` (ร่วมกับ node เจ้าของของแต่ละโฟลเดอร์)
- `tests/IdleRpg.Balance.Tests/`, `docs/balance/`

## ห้ามแตะ
- กติกาและนิยาม (`data/definitions/`)

## สัญญากับ node อื่น
- รับ: โหลดผ่าน `GameData` แล้วประกอบ character, stage, engine
- ให้: ผลเทียบก่อนและหลังสำหรับทุก PR ที่แก้ตัวเลข

## เอกสารที่ต้องอ่าน
- `data/balance/CLAUDE.md`, `docs/balance/report.md`

## คำสั่ง
```
dotnet run -c Release --project src/IdleRpg.Sim -- gate
dotnet run -c Release --project src/IdleRpg.Sim -- balance --out docs/balance/after
dotnet run -c Release --project src/IdleRpg.Sim -- compare --before docs/balance/balance.json --after docs/balance/after/balance.json
dotnet test tests/IdleRpg.Balance.Tests -c Release
dotnet test tests/IdleRpg.Balance.Tests -c Release --filter Category=Balance
```

## test ของการทดลอง
test ของการทดลองใหม่ต้องเรียกเฉพาะการทดลองนั้น (ไม่ใช่ `Balance.Run` ทั้งชุด) ใช้ build น้อยและ `MaxStage` ต่ำ

## ข้อผิดพลาดที่พบบ่อย
- ความสัมพันธ์จาก build สุ่มไม่ใช่สาเหตุ ให้ยืนยันด้วยตาราง "สลับทีละสกิล"
- เทียบสองรายงานต้องใช้ seed เดิม
- ด่านวัดผลต้องใกล้ขีดจำกัดของ level นั้น ด่านง่ายเกินวัดอะไรไม่ได้
- แพ้อาจเป็นเพราะหมดเวลา ไม่ใช่ตาย ให้แยกก่อนสรุป
- แก้ทีละเรื่อง ไม่งั้นบอกไม่ได้ว่าอะไรทำให้เปลี่ยน
