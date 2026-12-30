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
dotnet run -c Release --project src/IdleRpg.Sim -- balance --only swap,pair --out docs/balance/after
dotnet run -c Release --project src/IdleRpg.Sim -- balance --quick --out docs/balance/after
dotnet run -c Release --project src/IdleRpg.Sim -- bench
dotnet run -c Release --project src/IdleRpg.Sim -- whole --count 12 --out ../whole
dotnet run -c Release --project src/IdleRpg.Sim -- score --build ../whole/W1-0001.json --rolls --out ../score
dotnet run -c Release --project src/IdleRpg.Sim -- trial --out docs/balance/whole-build-trial.md
dotnet run -c Release --project src/IdleRpg.Sim -- search --size small --out balance-lab/small
```

## การรันรายงาน
- งานของทุกการทดลองเข้าคิวเดียว (`WorkQueue`) การทดลองใหม่ต้องส่งงานผ่านคิวให้หมดก่อนรอผลตัวแรก ห้ามใช้ `Parallel.For` เอง และห้ามรอผลจากในงานที่อยู่ในคิว
- ลำดับแถวและผลต้องไม่ขึ้นกับจำนวนเธรด
- การทดลองใหม่ต้องมีชื่อใน `Balance.StudyNames` และชื่อ `Study` ของแถวขึ้นต้นด้วยชื่อที่ `compare` ใช้จับคู่ (ส่วนหน้าขีด)
- `--quick` เทียบได้กับ `--quick` ด้วยกันเท่านั้น `compare` ไม่ยอมเทียบรายงานต่างโหมดหรือต่างขนาด
- `bench` มีไว้ให้คนอ่าน ห้ามใช้เป็นเงื่อนไขของ test หรือ CI

## build เต็มตัว (งาน 43)
- สร้างด้วย `BuildGenerator.WholeAt` / `Refit` ให้คะแนนด้วย `BuildScorer` เรียงด้วย `Score.Rank` ที่เดียว
- "เลเวลตัน" อ่านจากข้อมูล ห้ามใช้ `CharacterLevels` ของรายงานเดิมกับงานนี้
- ชุดสกิลจัดตามความจุของค่าไอเทมที่แย่ที่สุด build เดียวจึงถูกกติกาทุกค่าสุ่ม
- stat หรือค่าไอเทมใหม่ที่ "น้อยคือดี" ต้องเพิ่มใน `ItemRolls`

## ค้นหา build (งาน 44)
- รูปแบบผลและวิธีค้นอยู่ที่ `docs/balance/leaderboard-format.md` เปลี่ยน `Leaderboard.cs` ต้องแก้เอกสารและเลข `CurrentFormat`
- ผลเต็มอยู่ใน `balance-lab/` ห้าม commit commit ได้เฉพาะสรุปสั้น
- ห้ามปรับสมดุลตามผลค้นหาโดยเจ้าของเกมไม่ได้สั่ง และต้องเรียกผลว่า "แรงที่สุดที่หาเจอ"

## ลองปรับไอเทม (งาน 46)
- `WhatIfRun` รูปแบบผลและวิธีวัดอยู่ที่ `docs/balance/item-what-if.md` แก้แล้วต้องแก้เอกสาร
- สองฝั่ง (ก่อนและหลัง) ต้องมีทางเลือกเท่ากันเสมอ ทางเลือกที่เพิ่มฝั่งเดียวทำให้ไอเทมดูแรงหรืออ่อนปลอม
- อ่านร่างอย่างเดียว ห้ามเขียน `data/`

## test ของการทดลอง
test ของการทดลองใหม่ต้องเรียกเฉพาะการทดลองนั้น (ไม่ใช่ `Balance.Run` ทั้งชุด) ใช้ build น้อยและ `MaxStage` ต่ำ

## ข้อผิดพลาดที่พบบ่อย
- ความสัมพันธ์จาก build สุ่มไม่ใช่สาเหตุ ให้ยืนยันด้วยตาราง "สลับทีละสกิล"
- เทียบสองรายงานต้องใช้ seed เดิม
- ด่านวัดผลต้องใกล้ขีดจำกัดของ level นั้น ด่านง่ายเกินวัดอะไรไม่ได้
- แพ้อาจเป็นเพราะหมดเวลา ไม่ใช่ตาย ให้แยกก่อนสรุป
- แก้ทีละเรื่อง ไม่งั้นบอกไม่ได้ว่าอะไรทำให้เปลี่ยน
