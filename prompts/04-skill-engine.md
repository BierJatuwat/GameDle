# งาน 04: ระบบใช้สกิล

คุณกำลังพัฒนาเกม idle RPG ที่ผู้เล่นวางแผนไว้ก่อนแล้วปล่อยให้ตัวละครสู้เอง อ่าน `CLAUDE.md` ก่อน แล้วอ่านส่วนที่งานนี้ใช้:
- docs/engine/02-combat-rules.md ข้อ 3, 6, 7, 11, 12
- docs/shared/05-data-schema.md

## เป้าหมาย
ยูนิตใช้สกิลจากข้อมูลได้เองตามลำดับและเงื่อนไข

## ก่อนเริ่ม
- ยืนยันว่างาน 03 merge แล้ว และ `dotnet test` ผ่านทั้งหมด ถ้าไม่ผ่านให้หยุดและรายงาน
- สร้าง branch `task/04-skill-engine`
- สรุปแผนสั้นๆ ว่าจะสร้างหรือแก้ไฟล์ใด แล้วลงมือได้เลย หยุดถามเฉพาะเมื่อกติกาขัดกันหรือการเดาผิดจะต้องรื้อหลายไฟล์

## สิ่งที่ต้องทำ
1. cooldown, MP และการฟื้น MP, เวลาร่าย, action lock, การขัดร่าย, เป้าตายระหว่างร่าย
2. ตัวตีความ effect: `damage` (รวมหลายฮิตและ `neverMiss`), `heal`, `shield`, `displace` ผ่าน registry ที่เพิ่ม type ใหม่ได้โดยไม่แก้ loop หลัก
3. `ConditionEvaluator`: เงื่อนไขตั้งต้นตาม `category` และรองรับการแทนที่รายสกิลด้วยชุดเงื่อนไข `selfHpBelow, allyHpBelow, targetHpBelow, minTargets, mpAbove, enemyCastingBig, targetHasStatus, targetLacksStatus, bossOnly` รวมกันแบบ AND
4. ค่าตามเลเวล `base + perLevel × (level−1)`
5. event: castStart, castInterrupted, cast, heal, shieldGain, shieldBreak, jump และ `damage.sourceId` ต้องระบุสกิล

## ห้ามทำ
- ห้ามทำ `status`, `modifier`, `overTime`, `area`, `summon`, `trigger` (งานถัดไป) ถ้าพบให้ข้ามพร้อม log ระดับ debug ใน test เท่านั้น

## เกณฑ์ว่าเสร็จ
- [ ] Burning Hands Lv5 ที่ mAtk 100, ไม่คริ, ความแกว่ง 100%, เกราะ 0 ทำ 245 ต่อเป้า
- [ ] Magic Missile Lv5 ยิง 7 ลูก รวม 315 ในเงื่อนไขเดียวกัน และไม่มี event miss
- [ ] สกิลหมู่ไม่ถูกใช้เมื่อโดนได้เป้าเดียวและยังมีศัตรูอื่น แต่ใช้เมื่อเหลือตัวเดียว
- [ ] MP ไม่พอหรือ cooldown ไม่พร้อม แล้วข้ามไปสกิลถัดไปในลำดับ
- [ ] โล่รับก่อน hp และใช้ก้อนที่หมดอายุก่อน
- [ ] `dotnet build` ไม่มี warning และ test ทั้งหมดผ่าน รวม test เก่า

## ปิดงาน
- จดข้อสมมติใหม่ลง `docs/shared/07-decisions.md`
- commit แล้วสรุป: ทำอะไร ผลของแต่ละเกณฑ์ ข้อสมมติ และสิ่งที่ค้าง
