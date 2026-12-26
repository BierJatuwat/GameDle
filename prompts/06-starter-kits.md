# งาน 06: Fighter กับ Sorcerer ชุดแรก

คุณกำลังพัฒนาเกม idle RPG ที่ผู้เล่นวางแผนไว้ก่อนแล้วปล่อยให้ตัวละครสู้เอง อ่าน `CLAUDE.md` ก่อน แล้วอ่านส่วนที่งานนี้ใช้:
- docs/character/03-progression.md ข้อ 5–8
- docs/character/04-classes.md หัวข้อ Fighter และ Sorcerer
- data/skills.json
- data/class-base-stats.json

## เป้าหมาย
สร้างยูนิตจาก class level 1 ได้จริง พร้อมกลไกขั้น I

## ก่อนเริ่ม
- ยืนยันว่างาน 05 merge แล้ว และ `dotnet test` ผ่านทั้งหมด ถ้าไม่ผ่านให้หยุดและรายงาน
- สร้าง branch `task/06-starter-kits`
- สรุปแผนสั้นๆ ว่าจะสร้างหรือแก้ไฟล์ใด แล้วลงมือได้เลย หยุดถามเฉพาะเมื่อกติกาขัดกันหรือการเดาผิดจะต้องรื้อหลายไฟล์

## สิ่งที่ต้องทำ
1. `IUnitStatCalculator` และตัวชั่วคราวที่อ่าน `class-base-stats.json`
2. `UnitFactory`: คลาส + เลเวลสกิล + loadout + นิสัย + ช่องเริ่ม → ยูนิต
3. passive 4 ตัวจากข้อมูล (Elemental Affinity ต้องเลือกธาตุ)
4. `GaugeSystem` แบบขยายได้: นับ, เต็ม, เลือกวิธีใช้ตามเงื่อนไข แล้วทำ 2 อย่าง: Momentum ตีฟรี 30% P.atk และ Metamagic Empowered +12%
5. เปิดให้ใส่ค่าตามขั้น I–V ได้จากข้อมูล ย้ายค่าไปไว้ใน `data/class-tiers.json`

## ห้ามทำ
- ห้ามทำสายย่อยและขั้น II ขึ้นไป
- ห้ามทำคลาสอื่น

## เกณฑ์ว่าเสร็จ
- [ ] Fighter ตีโดนครบ 4 แล้วมี `gaugeUse` 1 ครั้ง และการตีฟรีไม่เพิ่ม gauge
- [ ] Cleave โดน 3 เป้านับ Momentum 1
- [ ] เวทที่ 5 ได้ +12% และไม่ถูกนับเป็นเวทแรกของรอบใหม่
- [ ] Weapon Training Lv5 เพิ่ม pAtk 10%
- [ ] `dotnet build` ไม่มี warning และ test ทั้งหมดผ่าน รวม test เก่า

## ปิดงาน
- จดข้อสมมติใหม่ลง `docs/shared/07-decisions.md`
- commit แล้วสรุป: ทำอะไร ผลของแต่ละเกณฑ์ ข้อสมมติ และสิ่งที่ค้าง
