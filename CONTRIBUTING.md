# ทำงานร่วมกัน

repo แบ่งเป็น node หลายคน (และ AI ของแต่ละคน) ทำพร้อมกันได้ถ้าอยู่คนละ node
แผนที่ node อยู่ใน `CLAUDE.md` ส่วนรายละเอียดอยู่ใน `CLAUDE.md` ของแต่ละโฟลเดอร์ใน `src/`

| node | ดูแลอะไร |
|---|---|
| contracts | type ที่ใช้ร่วมกัน และตัวโหลดข้อมูล |
| engine | กติกาต่อสู้ |
| character | คลาส สกิล build |
| item | ไอเทม |
| stage | ศัตรู ด่าน |
| balance | ตัวเลขและเครื่องจำลอง |
| ui | หน้าเว็บ (`src/IdleRpg.Web`, `client/`) |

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
กติกาและวิธีเพิ่มของอยู่ใน `docs/items/09-items.md`

1. **item** ลองทำด้วยข้อมูลก่อน: `trigger` เมื่อ `hitTaken` กับ effect ที่มีอยู่ ถ้าพอ จบในคน node เดียว (`data/definitions/items/`, `data/balance/items/`)
2. ถ้าไม่มี effect ที่ลด cooldown ได้ ให้เปิด issue ขอ: ชื่อ `rule` พร้อมพารามิเตอร์ที่เสนอ
3. **contracts** (PR แยก) เพิ่มชื่อ rule ใน `ItemRules.Known`
4. **engine** (PR แยก) เขียน handler พร้อม test ด้วยข้อมูลจำลอง build ที่ไม่ใส่ไอเทมต้องได้ผลเดิมทุกไบต์
5. **item** (PR แยก) นิยามไอเทมที่อ้าง rule นั้น
6. **balance** (PR แยก) ปรับตัวเลข เมื่อเจ้าของเกมสั่ง
7. **ui** (PR แยก) เฉพาะเมื่อต้องการคำอธิบายของ rule ใหม่

item ไม่อ้าง engine ตรงๆ สองฝั่งคุยกันผ่าน type ใน contracts เท่านั้น

## ตัวช่วยรันบนเบราว์เซอร์ (`browser/`)

ให้เพื่อนในทีมช่วยวัดระหว่างที่ server ค้นหา build อยู่ ไม่อยู่ใน solution เพราะต้องมี workload เพิ่ม

```
dotnet workload install wasm-tools
node browser/publish.mjs
```

คำสั่งหลังใช้ราว 3 นาที ผลไปอยู่ใน `src/IdleRpg.Web/wwwroot/browser-helper/` (ไม่เข้า git)
**แก้โค้ดกติกาหรือตัวจำลองแล้วต้องรันใหม่** ไม่อย่างนั้นเว็บซ่อนปุ่ม "ช่วยรัน" และบอกว่าตัวช่วยเก่า
`deploy/Dockerfile` และ CI build ส่วนนี้เอง
