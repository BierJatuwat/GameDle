# ตัวเลขสมดุล

เจ้าของคือ node balance (`src/IdleRpg.Sim/CLAUDE.md`) ร่วมกับ node ของแต่ละโฟลเดอร์ (`engine`, `character`, `stages`)
รูปแบบไฟล์: `id,param,base,perLevel,unit` ดู `docs/shared/05-data-schema.md`
หนึ่ง PR แก้เรื่องเดียว แก้เฉพาะค่า ถ้าต้องเพิ่มแถว นิยามต้องอ้างถึงด้วย

## หลังแก้ ต้องรันตามนี้
ก่อนแก้ ให้เก็บรายงานฐาน:
```
dotnet run -c Release --project src/IdleRpg.Sim -- balance --out ../before
```
หลังแก้:
```
dotnet test -c Release
dotnet run -c Release --project src/IdleRpg.Sim -- gate
dotnet run -c Release --project src/IdleRpg.Sim -- balance --out ../after
dotnet run -c Release --project src/IdleRpg.Sim -- compare --before ../before/balance.json --after ../after/balance.json
```
แนบผล compare ใน PR `gate` มี 1 ข้อที่ไม่ผ่านอยู่แล้ว (single, Sorcerer) ดู `docs/shared/07-decisions.md`
