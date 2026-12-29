# ตัวเลขสมดุล

เจ้าของคือ node balance (`src/IdleRpg.Sim/CLAUDE.md`) ร่วมกับ node ของแต่ละโฟลเดอร์ (`engine`, `character`, `stages`)
รูปแบบไฟล์: `id,param,base,perLevel,unit` ดู `docs/shared/05-data-schema.md`
หนึ่ง PR แก้เรื่องเดียว แก้เฉพาะค่า ถ้าต้องเพิ่มแถว นิยามต้องอ้างถึงด้วย

## เมื่อเจ้าของเกมสั่งตรวจ balance ให้รันตามนี้
ก่อนแก้ ให้เก็บรายงานฐาน:
```
dotnet run -c Release --project src/IdleRpg.Sim -- balance --out ../before
```
หลังแก้:
```
dotnet test -c Release
dotnet test -c Release --filter Category=Balance
dotnet run -c Release --project src/IdleRpg.Sim -- gate
dotnet run -c Release --project src/IdleRpg.Sim -- balance --out ../after
dotnet run -c Release --project src/IdleRpg.Sim -- compare --before ../before/balance.json --after ../after/balance.json
```
แนบผล compare ใน PR `gate` ต้องผ่านครบ 4 ข้อ
