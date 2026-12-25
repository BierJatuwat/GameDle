# ชุดเริ่มต้นสำหรับ Claude Code

## วิธีใช้
1. แตกไฟล์ทั้งหมดลงโฟลเดอร์ repo ใหม่ แล้วเปิด Claude Code ในโฟลเดอร์นั้น
2. วางเนื้อหาของ `prompts/00-bootstrap.md` หรือพิมพ์ว่า `ทำงานตาม prompts/00-bootstrap.md`
3. ตรวจสรุปและผล test แล้ว merge branch
4. เริ่ม session ใหม่หรือใช้ `/clear` แล้วทำไฟล์ถัดไป ทีละไฟล์ตามลำดับ

ไม่ต้องอธิบายเกมเพิ่ม กติกาทั้งหมดอยู่ใน `docs/` และ Claude Code อ่าน `CLAUDE.md` เองทุก session

ถ้าทำไม่จบใน session เดียว ให้พิมพ์ว่า `ทำงาน NN ต่อ อ่าน prompt เดิม แล้วดู git log กับ test ว่าถึงไหนแล้ว`

## ลำดับงาน
| งาน | ทำอะไร | จุดที่คุณต้องดู |
|---|---|---|
| 00 | [ตั้งโครง project](prompts/00-bootstrap.md) |  |
| 01 | [RNG เลขจำนวนเต็ม และสนามหกเหลี่ยม](prompts/01-primitives.md) |  |
| 02 | [โมเดลข้อมูลและตัวโหลด](prompts/02-data-loading.md) |  |
| 03 | [วงรอบการต่อสู้: เดินและโจมตีปกติ](prompts/03-battle-loop.md) |  |
| 04 | [ระบบใช้สกิล](prompts/04-skill-engine.md) |  |
| 05 | [สถานะ บัฟ และผลต่อเนื่อง](prompts/05-status-buff.md) |  |
| 06 | [Fighter กับ Sorcerer ชุดแรก](prompts/06-starter-kits.md) |  |
| 07 | [ศัตรูและด่าน](prompts/07-stages.md) |  |
| 08 | [เครื่องจำลอง และด่านตรวจว่าแกนเกมใช้ได้](prompts/08-sim-gate.md) | หยุดดูผลก่อน |
| 09 | [หน้าเว็บดู replay](prompts/09-replay-web.md) | หยุดดูผลก่อน |
| 10 | [ระบบ build: แต้ม tree เพดาน multiclass](prompts/10-progression.md) |  |
| 11 | [ขั้นอาชีพ I–V](prompts/11-class-tiers.md) |  |
| 12 | [สกิลทั้งหมดของ Fighter](prompts/12-class-fighter.md) |  |
| 13 | [สกิลทั้งหมดของ Rogue](prompts/13-class-rogue.md) |  |
| 14 | [สกิลทั้งหมดของ Sorcerer](prompts/14-class-sorcerer.md) |  |
| 15 | [สกิลทั้งหมดของ Cleric](prompts/15-class-cleric.md) |  |
| 16 | [สกิลทั้งหมดของ Bard](prompts/16-class-bard.md) |  |
| 17 | [สัตว์คู่หู](prompts/17-companions.md) |  |
| 18 | [หน้าจัด build](prompts/18-build-editor.md) | หยุดดูผลก่อน |
| 19 | [ค้นหา build ที่แรงเกินหรืออ่อนเกิน](prompts/19-balance.md) | หยุดดูผลก่อน |
| 20 | [แคมเปญและปาร์ตี้](prompts/20-campaign.md) | หยุดดูผลก่อน |

งาน 08 สำคัญที่สุด ถ้าสายหมู่กับสายเดี่ยวไม่ต่างกันจริง ให้แก้ตรงนั้นก่อน อย่าเพิ่งเติมอาชีพ

## เมื่ออยากเปลี่ยนกติกา
แก้ไฟล์ใน `docs/` หรือ `data/` ก่อน commit แล้วบอก Claude Code ว่า `กติกาใน docs/... เปลี่ยน ปรับโค้ดและ test ให้ตรง` ตั้งแต่เริ่มเขียนโค้ด ให้ยึดไฟล์ใน repo เป็นหลัก

## ยังต้องออกแบบก่อนทำต่อจากงาน 20
ระบบ stat, ไอเทมและรางวัล, รายได้ออฟไลน์, awake ของสกิลเลเวลสูง และ engine จริง
