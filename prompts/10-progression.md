# งาน 10: ระบบ build: แต้ม tree เพดาน multiclass

คุณกำลังพัฒนาเกม idle RPG ที่ผู้เล่นวางแผนไว้ก่อนแล้วปล่อยให้ตัวละครสู้เอง อ่าน `CLAUDE.md` ก่อน แล้วอ่านส่วนที่งานนี้ใช้:
- docs/character/03-progression.md ทั้งไฟล์
- docs/shared/05-data-schema.md

## เป้าหมาย
ตรวจได้ว่า build หนึ่งถูกกฎไหม และแปลงเป็นยูนิตได้

## ก่อนเริ่ม
- ยืนยันว่างาน 09 merge แล้ว และ `dotnet test` ผ่านทั้งหมด ถ้าไม่ผ่านให้หยุดและรายงาน
- สร้าง branch `task/10-progression`
- สรุปแผนสั้นๆ ว่าจะสร้างหรือแก้ไฟล์ใด แล้วลงมือได้เลย หยุดถามเฉพาะเมื่อกติกาขัดกันหรือการเดาผิดจะต้องรื้อหลายไฟล์

## สิ่งที่ต้องทำ
1. โมเดล `CharacterBuild` ตามข้อ 9 และแปลงไปกลับ JSON
2. `BuildValidator` คืนข้อผิดพลาดทั้งหมดพร้อมรหัสคงที่ เช่น `POINTS_EXCEEDED`, `WRONG_CLASS_POINTS`, `PREREQ_NOT_MET`, `ABOVE_CAP`, `NOT_UNLOCKED`, `TOO_MANY_ACTIVE`, `TOTAL_LEVEL_EXCEEDED`, `SUBCLASS_NOT_AVAILABLE`, `AWAKE_CHOICE_MISSING`
3. ฟังก์ชันล้วน: แต้มที่มีต่อคลาส, เพดานต่อสกิล, สกิลที่ลงแต้มได้ตอนนี้, ขั้นอาชีพ
4. synergy ตามข้อ 5 ต่อเข้ากับการคำนวณดาเมจและฮีล
5. ระบบ awake ในข้อมูลสกิล: `awakes: [{ tier: 1, effects/patch }, { tier: 2, choices: [a, b] }, { tier: 3, ... }]` แล้วเติมให้ 8 สกิล active ของ Fighter และ Sorcerer เลเวล 1 ตามตาราง Awake
6. ใช้ข้อมูลจาก `skills-source.json` สร้าง test ของ tree ได้ โดยไม่ต้องแปลงสกิลที่ยังไม่มี

## ห้ามทำ
- ห้ามออกแบบ awake ให้สกิล class level 2 ขึ้นไป
- ห้ามทำ UI

## เกณฑ์ว่าเสร็จ
- [ ] ตารางตัวอย่างเพดานในข้อ 4 ผ่านทั้ง 6 แถว
- [ ] build ที่มีคลาสไม่มีในเกม เช่น Wizard ต้องได้ `UNKNOWN_CLASS`
- [ ] แต้มของ Rogue ลงใน Burning Hands ไม่ได้
- [ ] ลำดับ [Rogue×4, Sorcerer] กับ [Sorcerer, Rogue×4] ให้เพดานและแต้มเท่ากันเมื่อทุกคลาสจบ job 20
- [ ] awake ทุกตัวที่เติมมี test ผลอย่างน้อย 1 ข้อ
- [ ] `dotnet build` ไม่มี warning และ test ทั้งหมดผ่าน รวม test เก่า

## ปิดงาน
- จดข้อสมมติใหม่ลง `docs/shared/07-decisions.md`
- commit แล้วสรุป: ทำอะไร ผลของแต่ละเกณฑ์ ข้อสมมติ และสิ่งที่ค้าง
