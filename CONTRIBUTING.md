# ทำงานร่วมกัน

repo แบ่งเป็น node หลายคน (และ AI ของแต่ละคน) ทำพร้อมกันได้ถ้าอยู่คนละ node
แผนที่ node อยู่ใน `CLAUDE.md` ส่วนรายละเอียดอยู่ใน `CLAUDE.md` ของแต่ละโฟลเดอร์ใน `src/`

| node | ดูแลอะไร |
|---|---|
| contracts | type ที่ใช้ร่วมกัน และตัวโหลดข้อมูล |
| engine | กติกาต่อสู้ |
| character | คลาส สกิล build |
| item | ไอเทม (ยังว่าง) |
| stage | ศัตรู ด่าน |
| balance | ตัวเลขและเครื่องจำลอง |
| ui | หน้าเว็บ |

## กติกา 5 ข้อ
1. **branch ชื่อ `<node>/<เรื่อง>`** เช่น `character/bard-songs` และ **1 PR อยู่ใน node เดียว** (CI จะเตือนถ้าแตะหลาย node)
2. **อยากได้ของจาก node อื่น ให้เปิด issue "ขอของข้าม node"** อย่าแก้เอง
3. **แก้ contracts ต้องแยก PR** และให้เจ้าของ node ที่โดนผลเห็นด้วยก่อน merge
4. **PR ของ balance แก้เรื่องเดียว** ส่วนการรัน gate และแนบผล compare ทำเมื่อเจ้าของเกมสั่งตรวจ balance (ดู `data/balance/CLAUDE.md`) ใน CI ให้ติด label `balance` หรือสั่ง workflow เอง
5. ก่อนส่ง PR: `dotnet build -c Release` ไม่มี warning และ `dotnet test -c Release` ผ่าน

ถ้าแก้โค้ดโดยไม่ตั้งใจเปลี่ยนพฤติกรรม ให้พิสูจน์ด้วย snapshot:
```
dotnet run -c Release --project src/IdleRpg.Sim -- snapshot --out before.txt
dotnet run -c Release --project src/IdleRpg.Sim -- snapshot --out after.txt
git diff --no-index before.txt after.txt
```

## ตัวอย่าง: ไอเทม "โดนตีแล้วลด cooldown"
ระบบไอเทมยังไม่มี ตัวอย่างนี้แสดงลำดับเมื่อถึงเวลาทำ

1. **item** เปิด issue ขอ contracts: "ยูนิตต้องมีผลจากของสวมใส่ที่ทำงานตอนโดนตี" พร้อม type ที่เสนอ เช่น รายการ trigger ติดมากับ `UnitSpec`
2. **contracts** (PR แยก) เพิ่ม type ให้ item และ engine เห็นด้วย ค่าว่างต้องให้ผลเหมือนเดิมทุกไบต์
3. **engine** (PR แยก) ทำให้ trigger ตอนโดนตีลด cooldown ได้ พร้อม test ด้วยข้อมูลจำลอง และ event ใน log
4. **item** (PR แยก) นิยามไอเทมใน `data/definitions/items/`, ตัวโหลด และประกอบเป็นผลที่ใส่ใน `UnitSpec`
5. **balance** (PR แยก) ใส่ตัวเลขใน `data/balance/items/` รัน gate และ compare
6. **ui** (PR แยก) เพิ่มช่องใส่ไอเทมและคำอธิบาย

item ไม่อ้าง engine ตรงๆ สองฝั่งคุยกันผ่าน type ใน contracts เท่านั้น
