# งาน 26: ปรับตัวเลขสกิล + เครื่องวัดสายหนัก/เบา + CI เร็วขึ้น

คุณกำลังพัฒนาเกม idle RPG ที่ผู้เล่นวางแผนไว้ก่อนแล้วปล่อยให้ตัวละครสู้เอง
อ่าน `CLAUDE.md`, `CONTRIBUTING.md`, `src/IdleRpg.Sim/CLAUDE.md` และ `data/balance/CLAUDE.md` ก่อนเริ่ม

## เป้าหมาย
- "สกิลหนักไม่กี่ตัว" กับ "สกิลเล็กหลายตัว" ต้องเล่นได้จริงทั้งคู่
- Fireball แรงกว่า Burning Hands ที่ upcast เต็ม
- Rogue เบา ถี่ และเด่นเป้าเดี่ยว
- Bard ทำได้ทุกอย่างแต่ไม่นำห่าง

## ก่อนเริ่ม
- `dotnet test -c Release` ต้องผ่านทั้งหมด แล้วเก็บ snapshot และรายงาน balance ฐานไว้
- ทำทีละ PR ตามลำดับ หยุดถามเฉพาะเมื่อกติกาขัดกัน

---

## PR 1: `ci/faster-tests`
CI บน main โตจาก 3 นาทีเป็น 29 นาทีใน 1 วัน สาเหตุที่วัดหรืออ่านจากโค้ดได้:
- CI รันแบบ Debug ซึ่งช้ากว่า Release ราว 7 เท่า (`gate`: 168 วิ กับ 24 วิ ในเครื่องเดียวกัน)
- test ใน `IdleRpg.Balance.Tests` เรียก `Balance.Run` เต็มชุด 4 ครั้ง ทุกการทดลองใหม่ที่เพิ่มจึงถูกรันซ้ำ 4 รอบ

ทำตามนี้:
1. `ci.yml` งาน `build-test` ใช้ `dotnet build -c Release` และ `dotnet test -c Release --no-build`
2. `on.push` จำกัดเฉพาะ `main` ส่วน `pull_request` เหมือนเดิม จะได้ไม่รันซ้ำสองรอบ
3. เพิ่ม `concurrency` ต่อ branch และยกเลิกรอบเก่าของ PR เมื่อมี push ใหม่ (ไม่ยกเลิกรอบของ `main`)
4. `on.push` ข้ามเมื่อแก้เฉพาะ `prompts/**` หรือ `docs/balance/**`
5. test ของ `Balance.Run`:
   - `Roles_are_measured_apart...` และ `The_stat_study...` เรียกเฉพาะการทดลองที่ตัวเองตรวจ ไม่ใช่ทั้งชุด
   - `The_same_seed_gives_the_same_report...` ยังรันทั้งชุด 2 รอบ แต่ใช้ `MaxStage` ต่ำ เช่น 5 เพราะตรวจแค่ว่าผลเท่ากัน
   - ห้ามลบ test และห้ามลดสิ่งที่ตรวจ
6. กติกาใหม่ใน `src/IdleRpg.Sim/CLAUDE.md`: test ของการทดลองใหม่ต้องเรียกเฉพาะการทดลองนั้น ใช้ build น้อยและ `MaxStage` ต่ำ
7. กติกาใหม่ใน `CLAUDE.md`: หลัง push ไม่ต้องนั่งรอ CI ถ้า `dotnet test -c Release` ในเครื่องผ่านแล้ว ให้ทำงานต่อได้ และแจ้งเจ้าของเกมเฉพาะเมื่อ CI ไม่ผ่าน

แล้ววัดความเร็วของไฟต์ด้วย: `gate` ก่อนและหลัง merge งาน 25 (`7f7e309` กับ `a7e630d`) ในเครื่องเดียวกัน เทียบ ms ต่อไฟต์ด้วย preset ชุดเดียวกัน
ถ้าช้าลงเกิน 20% ให้หาจุดและแก้โดย snapshot ต้องเหมือนเดิมทุกบรรทัด
จุดที่น่าสงสัยคือ `Barred` ที่ไล่ทุกยูนิตและทุกพื้นที่ต่อช่องระหว่างหาทาง และ `Approach` ที่หาทางได้ถึง 3 รอบ
ลองข้ามทั้งหมดเมื่อไม่มีท่าใหญ่กำลังร่ายและไม่มีพื้นที่ค้าง

เป้าหมาย: CI ไม่เกิน 5 นาที ถ้าไม่ถึงให้รายงาน test ที่ช้าสุด 10 ตัว

## PR 2: `balance/planned-styles`
การทดลอง `loadoutStyle` ตอนนี้สุ่มแต้มก่อนแล้วค่อยเลือกสกิล `tall` จึงหยิบสกิลแพงที่เรียนแค่เลเวล 1 มาใส่ และทำให้สายหนักดูอ่อนเกินจริง

เพิ่มการทดลอง `plannedStyle` ที่**ลงแต้มตามสาย** (ของเดิมเก็บไว้):
- `heavy`: สุ่มสกิลดาเมจ 3 ตัวที่ปลดล็อก class level 6 ขึ้นไป (ที่ class level 5 ใช้ 4 ขึ้นไป)
- `light`: สุ่มสกิล 8 ตัวที่ปลดล็อก class level ไม่เกิน 3 เอาสกิลดาเมจก่อน
- ลงแต้ม: สกิลเป้าหมายจนตันทีละตัว → สกิลที่เป็นเงื่อนไขของเป้าหมายให้ถึง 5 → passive → สกิลเงื่อนไขที่เหลือ → อื่นๆ
- ใส่สกิล: เป้าหมายตามลำดับที่ขั้นสูงสุดที่ความจุพอ แล้วเติมด้วยสกิลอื่นที่เลเวลสูงสุด
- คลาสเดียว ไม่ใช้ธนู class level 5 และ 10 แบบละ 30 build รายงานคะแนน, ด่านต่อ preset และจำนวนสกิลที่ใส่

แก้ตัวสุ่ม build ทั่วไปด้วย: ถ้าไม่ได้ถือธนู ห้ามลงแต้มสกิล `ranged` และห้ามเลือกเป็น Magical Secrets
เก็บรายงานฐานใหม่หลัง PR นี้ เพื่อใช้เทียบกับ PR 3

## PR 3: `balance/skill-numbers`
ค่าเหล่านี้ลองในสำเนาของ repo แล้ว ให้ใส่ตรงตามตาราง (base / perLevel)

| ไฟล์ | แถว | เดิม | ใหม่ |
|---|---|---|---|
| bard.csv | `thunderwave,damage` | 9000 / 2800 | 9000 / 1500 |
| bard.csv | `shatter,damage` | 13500 / 2000 | 11500 / 1700 |
| bard.csv | `blade-dance,damage` | 13500 / 1600 | 31050 / 3700 |
| bard.csv | `phantasmal-killer,damage` | 22000 / 2500 | 37400 / 4250 |
| bard.csv | `phantasmal-killer,overTime.damage.total` | 22000 / 2500 | 37400 / 4250 |
| bard.csv | `grand-finale,grandFinale` | 20000 / 2500 | 34000 / 4000 |
| bard.csv | `grand-finale,grandFinale.perCharge` | 8000 / – | 12000 / – |
| bard.csv | `prismatic-spray,damage` | 35000 / 3800 | 91000 / 9900 |
| bard.csv | `power-word-kill,wordKill.boss` | 100000 / 10000 | 160000 / 16000 |
| cleric.csv | `flame-strike,damage` | 35000 / 3800 | 49000 / 5300 |
| cleric.csv | `harm,damage` | 49000 / 4900 | 73500 / 7350 |
| cleric.csv | `fire-storm,damage` | 38500 / 4000 | 57750 / 6000 |
| cleric.csv | `fire-storm,overTime.damage.total` | 12000 / 0 | 18000 / 0 |
| cleric.csv | `earthquake,damage` | 45000 / 4500 | 76500 / 7650 |
| fighter.csv | `whirlwind,damage` | 18000 / 2000 | 25200 / 2800 |
| fighter.csv | `execute,damage` | 30000 / 3000 | 48000 / 4800 |
| fighter.csv | `sunder-armor,damage` | 25000 / 2500 | 47500 / 4750 |
| fighter.csv | `earthshaker,damage` | 45000 / 4500 | 81000 / 8100 |
| fighter.csv | `thousand-cuts,damage` | 11000 / 1100 | 19800 / 2000 |
| fighter.csv | `crashing-leap,damage` | 24000 / 2600 | 33600 / 3650 |
| fighter.csv | `piercing-shot,damage` | 11000 / 1300 | 19800 / 2350 |
| fighter.csv | `arrow-rain,damage` | 18000 / 2000 | 32400 / 3600 |
| rogue.csv | `backstab,cooldown` | 4000 / – | 2500 / – |
| rogue.csv | `backstab,mp` | 3 / – | 2 / – |
| rogue.csv | `backstab,damage` | 13000 / 1600 | 9500 / 1150 |
| rogue.csv | `shadow-step,damage` | 20000 / 2200 | 28000 / 3100 |
| rogue.csv | `assassinate,damage` | 33000 / 3300 | 52800 / 5300 |
| rogue.csv | `toxic-cloud,area.poison.value` | 0 / 500 | 0 / 650 |
| rogue.csv | `death-strike,damage` | 90000 / 9000 | 144000 / 14400 |
| shared.csv | `rampage,damage` | 35000 / 3500 | 63000 / 6300 |
| sorcerer.csv | `burning-hands,damage` | 10500 / 3500 | 10500 / 3200 |
| sorcerer.csv | `magic-missile,damage` | 4500 / 0 | 3800 / 0 |
| sorcerer.csv | `fireball,damage` | 28000 / 3500 | 28000 / 9000 |
| sorcerer.csv | `wall-of-fire,area.damage` | 5500 / 600 | 6600 / 700 |
| sorcerer.csv | `cone-of-cold,damage` | 36000 / 4000 | 46800 / 5200 |
| sorcerer.csv | `chain-lightning,damage` | 45000 / 4500 | 58500 / 5850 |
| sorcerer.csv | `disintegrate,damage` | 75000 / 7500 | 86250 / 8600 |
| sorcerer.csv | `delayed-blast-fireball,area.damage` | 42000 / 4200 | 58800 / 5900 |
| sorcerer.csv | `finger-of-death,damage` | 61500 / 6000 | 79950 / 7800 |
| sorcerer.csv | `sunburst,damage` | 42000 / 4200 | 67200 / 6700 |
| sorcerer.csv | `incendiary-cloud,area.damage` | 11000 / 1100 | 22000 / 2200 |
| sorcerer.csv | `meteor-swarm,damage` | 140000 / 14000 | 154000 / 15400 |

ผลที่วัดได้ในสำเนา (คะแนนเฉลี่ย 30 build ต่อช่อง, 10 ไฟต์) ใช้เทียบทิศทาง ไม่ต้องตรงเป๊ะ:

| class level 10 | หนัก: เดิม → ใหม่ | เบา: เดิม → ใหม่ |
|---|---|---|
| Fighter | 194 → 208 | 240 → 240 |
| Rogue | 201 → 220 | 229 → 228 |
| Sorcerer | 226 → 234 | 226 → 234 |
| Cleric | 219 → 237 | 247 → 247 |
| Bard | 165 → 192 | 260 → 251 |

test เก่าที่ตรึงตัวเลขเดิม ให้แก้ตามค่าใหม่และรายงานว่าแก้ตัวไหน ห้ามลดความเข้มของ test

---

## ห้ามทำ
- ห้ามแก้ตัวเลขนอกตาราง ถ้าผลไม่เข้าเกณฑ์ให้รายงาน ไม่ต้องปรับเอง
- ห้ามแก้กติกา, ความจุ, stat และศัตรู

## เกณฑ์ว่าเสร็จ
- [ ] `gate` **ผ่านครบ 4 ข้อ** (ในสำเนา Sorcerer ข้อที่เคยไม่ผ่านได้ 11.3% จากเป้า 10%) แล้วแก้เอกสารที่เขียนว่ายอมรับข้อที่ไม่ผ่านไว้
- [ ] `plannedStyle` ที่ class level 10: `heavy` ตาม `light` ไม่เกิน 15% ทุกคลาส ยกเว้น Bard
- [ ] ดาเมจเป้าเดี่ยวที่เลเวลเท่ากัน: Fireball ขั้น 3 สูงกว่า Burning Hands ขั้น 3
- [ ] preset `single`: Rogue สูงกว่า Fighter และ preset `swarm`: Fighter สูงกว่า Rogue
- [ ] อัปเดตตารางตัวเลขใน `docs/character/04-classes.md` และจดใน `docs/shared/07-decisions.md`

## สรุปท้ายงาน
เวลา CI ก่อน/หลัง, ตาราง `plannedStyle` ก่อน/หลัง, ตาราง `weapon` ก่อน/หลัง,
สกิลที่ยังไม่คุ้มความจุมากที่สุด 10 ตัว และข้อที่ไม่เข้าเกณฑ์
