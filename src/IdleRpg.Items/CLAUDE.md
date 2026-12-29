# node: item

## หน้าที่
ไอเทม ช่องใส่ การสุ่มชิ้น เงื่อนไขการใส่ โบนัสชุด และผลของไอเทม (เจ้าของเกมสั่งสร้างในงาน 31)

## ไฟล์ที่เป็นเจ้าของ
- `src/IdleRpg.Items/`
- `data/definitions/items/`, `data/balance/items/`

## ห้ามแตะ
- โค้ดและข้อมูลของ node อื่น

## สัญญากับ node อื่น
- อ้างได้แค่ contracts
- ของที่ต้องให้ engine หรือ character ต้องเสนอเป็น type ใน contracts ก่อน

## เอกสารที่ต้องอ่าน
- `docs/shared/08-tags.md` เมื่อเกี่ยวกับ tag หรือเหตุการณ์
- `docs/items/09-items.md` (กติกาและวิธีเพิ่มของ)
- `docs/shared/07-decisions.md` หัวข้อ stat และไอเทม

## คำสั่ง
```
dotnet build src/IdleRpg.Items -c Release
dotnet test tests/IdleRpg.Integration.Tests -c Release
```

## ข้อผิดพลาดที่พบบ่อย
- ตัวเลขไอเทมตอนนี้เป็นร่าง ห้ามปรับสมดุลเองจนกว่าจะสั่ง
- การอัปเกรด การดรอป ร้านค้า และกระเป๋า ยังไม่เคาะ ห้ามทำ
- ห้ามมี `if` ที่เช็ก id ของไอเทมในโค้ด ผลแบบใหม่ทำเป็น `rule` ที่มี handler
