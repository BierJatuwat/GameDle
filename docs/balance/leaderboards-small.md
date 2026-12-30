# ผลค้นหา build ขนาด small (งาน 44)

**แรงที่สุดที่หาเจอ** ไม่ใช่แรงที่สุดที่เป็นไปได้ ข้อมูล `988b48a10997`, seed ค้นหา 1, รอบสุดท้าย seed 1000001000, 20 ไฟต์ต่อด่าน
วัดใหม่หลังกติกางาน 43c (ฮีลและบัฟคู่หู): โค้ด `579909ed1eb8`
ผลเต็มสร้างใหม่ได้ด้วย `search --size small --seed 1 --out balance-lab/small` (ไม่ commit)

## ด่านสูงสุดของแต่ละสาย (ไม่พาคู่หู / พาคู่หูชุดที่ดีที่สุด)

| สาย | swarm | pack | squad | duo | single | hazard | archers | dodgers | shieldwall | ritual | ambush | warband |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| Fighter | 76 / 79 | 71 / 74 | 68 / 71 | 66 / 68 | 76 / 81 | 74 / 75 | 71 / 74 | 68 / 72 | 72 / 75 | 69 / 71 | 68 / 70 | 64 / 67 |
| Rogue | 74 / 78 | 72 / 74 | 67 / 69 | 69 / 72 | 74 / 76 | 69 / 74 | 63 / 66 | 68 / 73 | 65 / 70 | 70 / 71 | 73 / 74 | 64 / 66 |
| Sorcerer | 73 / 75 | 77 / 80 | 71 / 75 | 75 / 75 | 74 / 76 | 83 / 85 | 70 / 74 | 75 / 78 | 79 / 83 | 76 / 79 | 70 / 77 | 75 / 78 |
| Cleric | 92 / 94 | 82 / 85 | 75 / 80 | 76 / 78 | 79 / 81 | 80 / 82 | 70 / 72 | 75 / 78 | 76 / 79 | 77 / 79 | 77 / 80 | 74 / 75 |
| Bard | 89 / 92 | 86 / 87 | 79 / 81 | 75 / 79 | 78 / 82 | 77 / 78 | 75 / 78 | 81 / 83 | 79 / 81 | 78 / 80 | 78 / 82 | 76 / 78 |
| Fighter+Rogue | 77 / 79 | 75 / 78 | 71 / 73 | 64 / 70 | 77 / 79 | 74 / 78 | 67 / 69 | 67 / 70 | 69 / 73 | 69 / 71 | 71 / 73 | 69 / 72 |
| Fighter+Sorcerer | 75 / 78 | 70 / 75 | 67 / 72 | 70 / 72 | 69 / 75 | 75 / 75 | 64 / 66 | 74 / 77 | 70 / 74 | 71 / 73 | 66 / 71 | 67 / 72 |
| Fighter+Cleric | 84 / 87 | 73 / 81 | 75 / 78 | 71 / 74 | 84 / 86 | 79 / 82 | 64 / 66 | 78 / 79 | 73 / 74 | 74 / 76 | 73 / 75 | 70 / 71 |
| Fighter+Bard | 84 / 86 | 77 / 82 | 80 / 83 | 74 / 76 | 79 / 82 | 82 / 84 | 73 / 75 | 74 / 77 | 72 / 74 | 73 / 75 | 75 / 78 | 74 / 75 |
| Rogue+Sorcerer | 76 / 79 | 75 / 77 | 68 / 72 | 74 / 77 | 72 / 75 | 66 / 69 | 68 / 73 | 71 / 75 | 67 / 71 | 73 / 76 | 66 / 69 | 67 / 70 |
| Rogue+Cleric | 77 / 80 | 83 / 85 | 76 / 78 | 76 / 80 | 77 / 80 | 78 / 80 | 67 / 69 | 72 / 76 | 75 / 77 | 69 / 71 | 67 / 72 | 72 / 75 |
| Rogue+Bard | 85 / 88 | 83 / 85 | 80 / 82 | 73 / 76 | 79 / 81 | 71 / 77 | 73 / 75 | 76 / 79 | 75 / 76 | 75 / 77 | 73 / 78 | 76 / 79 |
| Sorcerer+Cleric | 83 / 86 | 85 / 87 | 72 / 74 | 72 / 75 | 77 / 80 | 79 / 81 | 71 / 74 | 76 / 78 | 73 / 78 | 76 / 79 | 74 / 76 | 75 / 78 |
| Sorcerer+Bard | 89 / 91 | 79 / 82 | 78 / 78 | 73 / 76 | 80 / 82 | 77 / 78 | 70 / 73 | 76 / 79 | 76 / 79 | 82 / 83 | 73 / 76 | 74 / 78 |
| Cleric+Bard | 92 / 94 | 87 / 89 | 77 / 80 | 78 / 80 | 80 / 87 | 88 / 90 | 76 / 78 | 78 / 80 | 79 / 82 | 76 / 78 | 80 / 83 | 78 / 79 |

## รายการที่ควรดู

- **common** `item:stone-heart`: used by 13 of 15 lines
- **common** `skill:tumble`: used by 14 of 15 lines
- **behind** `Fighter+Rogue`: mean best stage 73.8, Cleric+Bard has 83.3
- **behind** `Rogue+Sorcerer`: mean best stage 73.6, Cleric+Bard has 83.3
- **behind** `Fighter+Sorcerer`: mean best stage 73.3, Cleric+Bard has 83.3
- **behind** `Fighter`: mean best stage 73.1, Cleric+Bard has 83.3
- **behind** `Rogue`: mean best stage 71.9, Cleric+Bard has 83.3
- **everywhere** `b31835d26beb5618d`: first of swarm, within 1 stage of the first in 5: dodgers, pack, squad, swarm, warband
- **everywhere** `bf5e051837143cfab`: first of squad, within 1 stage of the first in 3: pack, squad, warband
- **everywhere** `b001bd381f2c6ca79`: first of hazard, within 1 stage of the first in 10: ambush, archers, dodgers, duo, hazard, pack, shieldwall, single, squad, swarm
- **everywhere** `b049ba8a766d0aa80`: first of archers, within 1 stage of the first in 5: archers, dodgers, ritual, squad, warband
- **everywhere** `bea07d7138a38de8f`: first of shieldwall, within 1 stage of the first in 4: archers, ritual, shieldwall, warband
- **everywhere** `b936fedcb5498873d`: first of ritual, within 1 stage of the first in 6: dodgers, ritual, shieldwall, squad, swarm, warband
- **everywhere** `b2c03d07ea66364f0`: first of ambush, within 1 stage of the first in 9: ambush, dodgers, pack, ritual, shieldwall, single, squad, swarm, warband
- **everywhere** `bcf4d0f25eccfc6fa`: first of warband, within 1 stage of the first in 4: dodgers, pack, squad, warband
- **unused** (ไม่อยู่ในตัวเด่นตัวไหนเลย): skill:bulwark, skill:thousand-cuts, skill:last-stand, skill:master-of-war, skill:shadow-clone, skill:incendiary-cloud, skill:meteor-swarm, skill:mass-heal, skill:gate, skill:divine-intervention, skill:irresistible-dance, skill:grand-finale, skill:power-word-stun, skill:glibness, skill:power-word-kill, skill:foresight, skill:words-of-creation

การวัดที่ชนด่าน 100 บนกระดาน: 0

## คุณภาพของการค้นหา

**งบของ small ยังไม่พอ** อย่าใช้อันดับของรอบเดียวตัดสินสมดุล

- ค้น swarm, single, warband ด้วย seed 1, 2, 3: ตัวดีสุดของสายเดียวกันต่างกันเกิน 3 ด่านใน 12, 7 และ 5 จาก 15 สาย (ค่ากลาง 6, 3, 3 ด่าน สูงสุด 8, 21, 6)
- seed 3 เจอ Sorcerer ล้วนถือ headsman-greatsword (misty-step, arcane-apotheosis, time-stop, disintegrate) ผ่าน single ด่าน 97 ใน 8.5 วินาที ขณะที่ตัวอื่นได้ไม่เกิน 86 ส่วน seed 1 หาไม่เจอ (Sorcerer ได้ 76) วัดซ้ำด้วย seed 2000002000 ได้ 96
- เทียบกับสุ่มล้วนที่งบเท่ากัน (อันดับหนึ่ง / ค่าเฉลี่ยทุกสาย): swarm 94/84.4 กับ 91/83.6, single 87/80.2 กับ 83/78.9, warband 79/74.2 กับ 82/74.1 ใน warband สุ่มล้วนได้อันดับหนึ่งสูงกว่า ความต่างอยู่ในระดับเดียวกับความต่างระหว่าง seed
- คะแนนตอนค้นหาลดลงเมื่อวัดด้วย seed ใหม่ เฉลี่ย 1.0 ด่าน มากสุด 8

## เวลา

| ขนาด | เวลา |
|---|---|
| small | 62.7 นาที บน 8 เธรด ขณะมีงานอื่นรันอยู่ด้วย (วัดรอบนี้) |
| small | 19.6 นาที บน 12 เธรด (วัดเดิม งาน 44) |
| normal | ราว 1–1.5 ชั่วโมง บน 12 เธรด (ประมาณ) |
| night | ราว 4 ชั่วโมง บน 12 เธรด (ประมาณ) |
