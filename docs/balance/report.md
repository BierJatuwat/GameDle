# รายงาน balance

seed 1 · สุ่ม 400 build ต่อ level · 20 ไฟต์ต่อด่าน

**ด่านสูงสุด** คือด่านสูงสุดที่ชนะ ≥ 50% (0 = แพ้ตั้งแต่ด่าน 1) **คะแนน** คือผลรวมด่านสูงสุดของ preset swarm, pack, squad, duo, single เทียบกันได้เฉพาะใน level เดียวกัน

## ข้อเสนอปรับ (เรียงตามผลกระทบ ยังไม่ได้แก้ `data/`)

ตัวเลข "มี / ไม่มี" คือคะแนนเฉลี่ยของ build สุ่มคลาสเดียว คำนวณจาก `balance.json` เป็นความสัมพันธ์ ไม่ใช่การทดลองที่เปลี่ยนสกิลตัวเดียว
ค่าที่เสนอเป็นจุดเริ่มลอง ต้องรัน `balance` ใหม่แล้วใช้ `compare` ดูผล

1. **ลด Riposte** — percentile เฉลี่ย 84.4 (สูงสุดของเกม) อยู่ใน build บน 5% 43 ตัว ล่าง 5% 0 ตัว
   Rogue L3/L5/L10 มี 174/206/249 ไม่มี 127/166/213 · Fighter มี 183/224/278 ไม่มี 153/195/238
   ลอง: ดาเมจสวนกลับ `base` 12000 → 9000, `perLevel` 1200 → 900
2. **เพิ่มพลัง Rogue ที่ level 1** — เฉลี่ย 56.8 เทียบคลาสอื่น 69–86 (Fighter 86.3) ตัวอ่อนสุดได้ 19 (แพ้ swarm และ pack ตั้งแต่ด่าน 1)
   ตั้งแต่ level 3 ห่างจาก Fighter เหลือ 4–11%
   ลอง: `maxHp` พื้นฐาน 700 → 780 หรือ `pAtk` 60 → 68 (อย่างใดอย่างหนึ่งก่อน)
3. **เพิ่ม Sleep และ Hold Person** — Sleep อยู่ใน build ล่าง 5% 54 จาก 83 ตัว บน 5% 9 ตัว, Hold Person ล่าง 30 บน 2
   Sorcerer L1 มี Sleep 70 ไม่มี 84 · Bard L5 177 / 202 · Sorcerer L10 มี Hold Person 217 ไม่มี 245
   ลอง: Sleep `cooldownMs` 8000 → 6000, Hold Person `durationMs` 2000 → 3000
4. **ดาเมจ Bard ช่วงต้นพึ่ง Thunderwave ตัวเดียว** — Bard L1 มี 85 ไม่มี 52, L3 153 / 108, L10 254 / 210 และ Bard มีตัวอ่อนสุดของ L1 (10) กับ L10 (93)
   ลอง: เพิ่มดาเมจให้สกิลต้นอีกตัว (Blade Flourish) แล้วลด Thunderwave `perLevel` 2800 → 2200
5. **ฮีล Bard ขั้นสูงต่ำกว่าเป้ามาก** — L5 ได้ 75% ของ Cleric (ตามเป้า) แต่ L10 ได้ 29% (15.4 เทียบ 53.0 ต่อวินาที)
   ลอง: เพิ่มฮีลในสกิล Bard ระดับ class level 6 ขึ้นไป ให้ L10 ขึ้นราว 2.5 เท่า
6. **control และความอึดของ Bard ขั้นสูงเกินเป้า** — control 198% (L5) และ 187% (L10) ของ Sorcerer, อยู่รอด 272% ของ Cleric ที่ L10, ดาเมจ L10 96%
   ลอง: ลดระยะเวลาสถานะจากเพลงและสกิลคุมของ Bard ราว 40% แล้ววัดใหม่ (ทำคู่กับข้อ 3 เพราะคุมอย่างเดียวไม่ได้ช่วยให้ชนะ)
7. **สายผสม P กับ M เสียเปรียบ** — คู่ P+M ได้ 88–91% ของคลาสเดี่ยว ขณะที่คู่ชนิดเดียวกันและคู่กับ Bard ได้ 98–105%
   ลอง: ให้สกิลผสมบางส่วนคิดจากค่าที่สูงกว่า หรือเพิ่ม passive แปลง atk ให้คลาสอื่นนอกจาก Fighter (`spellblade`)
8. **passive เพิ่มค่าสถานะคุ้มน้อย** — `font-of-magic` บน 5% 0 / ล่าง 5% 29, `elemental-affinity` 1 / 27
   Sorcerer L1 มี Font of Magic 72 ไม่มี 84
   ลอง: เพิ่มค่าต่อเลเวลราว 50% (มีปัจจัยปน: แต้มที่ลง passive คือแต้มที่ไม่ได้ลงสกิลโจมตี)

**ตรวจแล้วไม่ต้องปรับ:** Quickened ขั้น V ได้ 101% ของ Empowered อย่างเดียว (Twinned 102%, Heightened 100%) · Fighter และ Cleric ที่ L10 ใกล้กัน (248 / 252)

**ข้อจำกัดของการวัด:** build สุ่มใช้เงื่อนไขปริยายและไม่ได้จับคู่สกิลให้เข้ากัน สกิลที่ต้องตั้งใจใช้คู่กันอาจถูกประเมินต่ำ และยังไม่ได้วัดคู่หู

## คะแนนต่อคลาส

### Level 1

| คลาส | คลาสเดียว: n | ต่ำสุด | กลาง | สูงสุด | เฉลี่ย | swarm | pack | squad | duo | single | ผสมที่มีคลาสนี้: เฉลี่ย |
|---|---|---|---|---|---|---|---|---|---|---|---|
| Fighter | 80 | 70 | 89 | 96 | 86.3 | 21 | 18 | 15.3 | 16.6 | 15.4 | - |
| Rogue | 80 | 19 | 62 | 73 | 56.8 | 12.9 | 10.5 | 9.9 | 10.9 | 12.6 | - |
| Sorcerer | 80 | 24 | 79.5 | 93 | 74.4 | 20.2 | 17.4 | 12.8 | 12.8 | 11.3 | - |
| Cleric | 80 | 44 | 71 | 86 | 70.2 | 17.3 | 14 | 11.7 | 13 | 14.2 | - |
| Bard | 80 | 10 | 70.5 | 100 | 69.2 | 18 | 16.4 | 12.3 | 12.3 | 10.2 | - |

### Level 3

| คลาส | คลาสเดียว: n | ต่ำสุด | กลาง | สูงสุด | เฉลี่ย | swarm | pack | squad | duo | single | ผสมที่มีคลาสนี้: เฉลี่ย |
|---|---|---|---|---|---|---|---|---|---|---|---|
| Fighter | 40 | 136 | 156.5 | 192 | 160.4 | 36 | 33.7 | 30.4 | 31 | 29.4 | 124.5 |
| Rogue | 40 | 105 | 163 | 198 | 154 | 32.8 | 31.9 | 29.9 | 29.9 | 29.6 | 117.8 |
| Sorcerer | 40 | 90 | 144.5 | 166 | 142.8 | 33 | 30 | 27.3 | 27.2 | 25.2 | 121.2 |
| Cleric | 40 | 103 | 148 | 179 | 148.7 | 32 | 30.1 | 27 | 29.5 | 30.1 | 117.4 |
| Bard | 40 | 38 | 149 | 177 | 135.2 | 30.2 | 29.2 | 26.7 | 26.2 | 22.9 | 128.1 |

### Level 5

| คลาส | คลาสเดียว: n | ต่ำสุด | กลาง | สูงสุด | เฉลี่ย | swarm | pack | squad | duo | single | ผสมที่มีคลาสนี้: เฉลี่ย |
|---|---|---|---|---|---|---|---|---|---|---|---|
| Fighter | 40 | 182 | 203 | 249 | 208 | 46.3 | 44.1 | 40.2 | 40.2 | 37.2 | 169.2 |
| Rogue | 40 | 150 | 184 | 228 | 187.1 | 39.2 | 38 | 36.1 | 36 | 37.8 | 162.1 |
| Sorcerer | 40 | 77 | 181 | 211 | 176.8 | 39 | 37 | 34.2 | 34.4 | 32.2 | 162.1 |
| Cleric | 40 | 133 | 192.5 | 221 | 193.5 | 42.5 | 39.9 | 36.4 | 38.1 | 36.6 | 165.6 |
| Bard | 40 | 50 | 190.5 | 247 | 186.3 | 42.8 | 40.7 | 37 | 35.3 | 30.4 | 176.3 |

### Level 10

| คลาส | คลาสเดียว: n | ต่ำสุด | กลาง | สูงสุด | เฉลี่ย | swarm | pack | squad | duo | single | ผสมที่มีคลาสนี้: เฉลี่ย |
|---|---|---|---|---|---|---|---|---|---|---|---|
| Fighter | 40 | 213 | 244.5 | 296 | 248.1 | 54.1 | 51.3 | 47.6 | 48 | 47 | 224.7 |
| Rogue | 40 | 194 | 222 | 269 | 229.1 | 47.1 | 46.4 | 44.8 | 45 | 45.8 | 224.3 |
| Sorcerer | 40 | 107 | 240.5 | 271 | 231.8 | 48.4 | 47.2 | 46.6 | 46.6 | 43.2 | 217.1 |
| Cleric | 40 | 214 | 255 | 285 | 252 | 56 | 52.7 | 48.4 | 48.9 | 46 | 229 |
| Bard | 40 | 93 | 242 | 288 | 236.2 | 52 | 49.9 | 47.8 | 46.2 | 40.4 | 241.8 |

## คลาสเดียวเทียบผสม

| level | เดี่ยว: n | เฉลี่ย | สูงสุด | ผสม: n | เฉลี่ย | สูงสุด |
|---|---|---|---|---|---|---|
| 1 | 400 | 71.4 | 100 | 0 | - | - |
| 3 | 200 | 148.2 | 198 | 200 | 122.7 | 167 |
| 5 | 200 | 190.3 | 249 | 200 | 168 | 222 |
| 10 | 200 | 239.4 | 296 | 200 | 228.5 | 301 |

## จุดเสี่ยง

### สายผสม 5/5 เทียบคลาสเดียว 10 (คะแนนเฉลี่ย)

ชนิด atk: Fighter, Rogue = P · Sorcerer, Cleric = M · Bard = ค่าที่สูงกว่า

| คู่ | ชนิด | คะแนน | % ของคลาสเดี่ยวเฉลี่ยสองฝั่ง |
|---|---|---|---|
| Fighter+Bard | max+P | 258 | 105 |
| Cleric+Bard | max+M | 252.8 | 102 |
| Fighter+Rogue | P+P | 245.5 | 103 |
| Rogue+Bard | max+P | 243.1 | 103 |
| Sorcerer+Bard | max+M | 242 | 102 |
| Sorcerer+Cleric | M+M | 236.8 | 98 |
| Fighter+Cleric | P+M | 225.1 | 90 |
| Rogue+Cleric | P+M | 218.4 | 91 |
| Fighter+Sorcerer | P+M | 212.3 | 88 |
| Rogue+Sorcerer | P+M | 201.4 | 88 |

| คลาสเดียว 10 | คะแนน |
|---|---|
| Cleric | 251.9 |
| Fighter | 248.5 |
| Bard | 244 |
| Sorcerer | 232 |
| Rogue | 226.2 |

### Sorcerer 10 (ขั้น V): วิธีใช้ gauge

build ชุดเดียวกัน ต่างกันแค่วิธีใช้ที่เปิดก่อน Empowered

| วิธีใช้ | คะแนน | % ของ empowered อย่างเดียว |
|---|---|---|
| empowered | 230.3 | 100 |
| twinned | 235.4 | 102 |
| quickened | 233.1 | 101 |
| heightened | 229.6 | 100 |

### Bard เทียบตัวจริงในแต่ละหน้าที่ (เป้า 75%)

คลาสเดียว เน้นสกิลของหน้าที่นั้น · damage/heal/control วัดต่อวินาทีใน `squad` ด่าน 8 (heal รวมโล่, control เป็นวินาทีของสถานะที่ใส่ศัตรูต่อวินาทีไฟต์ ×1000) · defense วัดวินาทีที่อยู่รอดใน `squad` ด่าน 25

| หน้าที่ | level | Bard | ตัวจริง | Bard ได้ % |
|---|---|---|---|---|
| damage | 5 | 543.8 | Sorcerer 740.44, Rogue 423.92, Fighter 532.92 | 73 |
| heal | 5 | 19.12 | Cleric 25.6 | 75 |
| defense | 5 | 12.14 | Fighter 6.14, Cleric 13.97 | 87 |
| control | 5 | 3658.5 | Sorcerer 1852.09 | 198 |
| damage | 10 | 796.82 | Sorcerer 829.92, Rogue 574.48, Fighter 594.25 | 96 |
| heal | 10 | 15.38 | Cleric 52.96 | 29 |
| defense | 10 | 20.51 | Fighter 4.64, Cleric 7.54 | 272 |
| control | 10 | 3288.13 | Sorcerer 1758.02 | 187 |

## สกิลใน build บน 5% และล่าง 5%

บน 5% มี 83 build, ล่าง 5% มี 83 build (คิดแยกตาม level แล้วรวม) นับสกิลที่ใส่ในช่อง passive ที่เรียน และวิธีใช้ gauge ที่เลือก **percentile เฉลี่ย** 50 คือกลางๆ

### สกิลที่มากับ build แรง (ใช้อย่างน้อย 20 build)

| สกิล | อยู่ใน build | บน 5% | ล่าง 5% | percentile เฉลี่ย |
|---|---|---|---|---|
| riposte | 123 | 43 | 0 | 84.4 |
| flame-strike | 25 | 1 | 0 | 77 |
| spirit-guardians | 34 | 1 | 0 | 73.9 |
| mass-cure-wounds | 27 | 1 | 0 | 71 |
| whirlwind | 50 | 8 | 0 | 70.4 |
| thunderwave | 210 | 24 | 0 | 67.4 |
| regenerate | 26 | 6 | 2 | 67.1 |
| execute | 39 | 6 | 0 | 66.3 |
| shatter | 71 | 5 | 0 | 65.4 |
| blade-dance | 30 | 2 | 0 | 65.2 |
| life | 95 | 4 | 3 | 64.7 |
| revivify | 79 | 0 | 3 | 63.2 |
| guardian | 88 | 17 | 1 | 63 |
| survivor | 27 | 4 | 0 | 62.7 |
| second-wind | 305 | 35 | 3 | 61.2 |

### สกิลที่มากับ build อ่อน

| สกิล | อยู่ใน build | บน 5% | ล่าง 5% | percentile เฉลี่ย |
|---|---|---|---|---|
| blinding-powder | 95 | 3 | 8 | 33.9 |
| hypnotic-pattern | 86 | 1 | 14 | 34.9 |
| vanish | 279 | 9 | 22 | 35.5 |
| cut-throat | 324 | 10 | 24 | 36.1 |
| sneak-training | 367 | 10 | 23 | 37.9 |
| hold-person | 304 | 2 | 30 | 38.3 |
| light-feet | 394 | 15 | 25 | 39.1 |
| poison-blade | 298 | 13 | 18 | 39.6 |
| elemental-affinity | 387 | 1 | 27 | 40.1 |
| reliable-talent | 40 | 0 | 1 | 40.1 |
| font-of-magic | 397 | 0 | 29 | 40.3 |
| heightened | 109 | 1 | 8 | 40.3 |
| backstab | 325 | 15 | 11 | 40.5 |
| sleep | 510 | 9 | 54 | 41.2 |
| quickened | 94 | 0 | 6 | 42.3 |

## อันดับ build

**ถนัด** คือ preset ที่ build นั้นสูงกว่าค่าเฉลี่ยของ level เดียวกันมากที่สุด

### Level 1: บนสุด 20

| อันดับ | build | คลาส | คะแนน | swarm | pack | squad | duo | single | ถนัด | สกิลและวิธีใช้ |
|---|---|---|---|---|---|---|---|---|---|---|
| 1 | L1-188 | Bard 1 | 100 | 27 | 24 | 18 | 17 | 14 | swarm | bardic-inspiration, cure-wounds, heroism, thunderwave |
| 2 | L1-358 | Bard 1 | 100 | 27 | 24 | 18 | 17 | 14 | swarm | bardic-inspiration, blade-flourish, cure-wounds, thunderwave |
| 3 | L1-008 | Bard 1 | 99 | 24 | 23 | 19 | 18 | 15 | pack | blade-flourish, cure-wounds, sleep, thunderwave |
| 4 | L1-029 | Bard 1 | 99 | 27 | 24 | 18 | 17 | 13 | swarm | cure-wounds, heroism, jack-of-all-trades, thunderwave |
| 5 | L1-129 | Bard 1 | 99 | 27 | 24 | 18 | 17 | 13 | swarm | bardic-inspiration, cure-wounds, heroism, jack-of-all-trades, thunderwave |
| 6 | L1-258 | Bard 1 | 99 | 27 | 23 | 18 | 17 | 14 | swarm | blade-flourish, cure-wounds, jack-of-all-trades, thunderwave |
| 7 | L1-239 | Bard 1 | 98 | 25 | 23 | 18 | 17 | 15 | pack | blade-flourish, cure-wounds, faerie-fire, jack-of-all-trades, thunderwave |
| 8 | L1-090 | Fighter 1 | 96 | 22 | 20 | 17 | 19 | 18 | duo | cleave, heavy-armor, power-strike, second-wind, shield-bash |
| 9 | L1-119 | Bard 1 | 95 | 24 | 23 | 18 | 17 | 13 | pack | cure-wounds, heroism, sleep, thunderwave |
| 10 | L1-149 | Bard 1 | 95 | 25 | 23 | 18 | 17 | 12 | pack | cure-wounds, faerie-fire, heroism, thunderwave |
| 11 | L1-191 | Fighter 1 | 95 | 22 | 20 | 17 | 18 | 18 | single | cleave, heavy-armor, power-strike, second-wind, shield-bash |
| 12 | L1-330 | Fighter 1 | 95 | 22 | 19 | 17 | 18 | 19 | single | cleave, heavy-armor, power-strike, second-wind, shield-bash |
| 13 | L1-339 | Bard 1 | 95 | 22 | 22 | 19 | 18 | 14 | pack | blade-flourish, cure-wounds, heroism, sleep, thunderwave |
| 14 | L1-010 | Fighter 1 | 94 | 22 | 19 | 16 | 19 | 18 | duo | cleave, power-strike, second-wind, shield-bash |
| 15 | L1-060 | Fighter 1 | 94 | 22 | 19 | 17 | 18 | 18 | single | cleave, power-strike, second-wind, shield-bash, weapon-training |
| 16 | L1-130 | Fighter 1 | 94 | 22 | 20 | 17 | 18 | 17 | duo | cleave, heavy-armor, power-strike, second-wind, shield-bash |
| 17 | L1-140 | Fighter 1 | 94 | 22 | 20 | 17 | 18 | 17 | duo | cleave, heavy-armor, power-strike, second-wind, shield-bash |
| 18 | L1-238 | Bard 1 | 94 | 24 | 22 | 18 | 17 | 13 | pack | cure-wounds, heroism, sleep, thunderwave |
| 19 | L1-310 | Fighter 1 | 94 | 22 | 19 | 16 | 19 | 18 | duo | cleave, power-strike, second-wind, shield-bash, weapon-training |
| 20 | L1-391 | Fighter 1 | 94 | 22 | 19 | 16 | 19 | 18 | duo | cleave, power-strike, second-wind, shield-bash |

### Level 1: ล่างสุด 20

| อันดับ | build | คลาส | คะแนน | swarm | pack | squad | duo | single | ถนัด | สกิลและวิธีใช้ |
|---|---|---|---|---|---|---|---|---|---|---|
| 381 | L1-329 | Bard 1 | 41 | 11 | 10 | 6 | 7 | 7 | pack | bardic-inspiration, blade-flourish, faerie-fire, jack-of-all-trades, sleep |
| 382 | L1-388 | Bard 1 | 41 | 11 | 10 | 6 | 7 | 7 | pack | bardic-inspiration, blade-flourish, faerie-fire, sleep |
| 383 | L1-303 | Rogue 1 | 40 | 8 | 7 | 7 | 9 | 9 | single | cut-throat, light-feet, poison-blade, sneak-training, vanish |
| 384 | L1-232 | Rogue 1 | 38 | 10 | 7 | 5 | 8 | 8 | single | cut-throat, light-feet, sneak-training, vanish |
| 385 | L1-208 | Bard 1 | 33 | 10 | 10 | 4 | 5 | 4 | pack | bardic-inspiration, faerie-fire, heroism, jack-of-all-trades |
| 386 | L1-218 | Bard 1 | 31 | 7 | 9 | 4 | 6 | 5 | pack | bardic-inspiration, faerie-fire, heroism, sleep |
| 387 | L1-099 | Bard 1 | 29 | 7 | 7 | 4 | 6 | 5 | duo | bardic-inspiration, faerie-fire, heroism, sleep |
| 388 | L1-075 | Sorcerer 1 | 24 | 10 | 6 | 3 | 4 | 1 | swarm | elemental-affinity, font-of-magic, shield, sleep |
| 389 | L1-094 | Sorcerer 1 | 24 | 10 | 6 | 3 | 4 | 1 | swarm | elemental-affinity, font-of-magic, shield, sleep |
| 390 | L1-114 | Sorcerer 1 | 24 | 10 | 6 | 3 | 4 | 1 | swarm | elemental-affinity, font-of-magic, shield, sleep |
| 391 | L1-125 | Sorcerer 1 | 24 | 10 | 6 | 3 | 4 | 1 | swarm | elemental-affinity, font-of-magic, shield, sleep |
| 392 | L1-295 | Sorcerer 1 | 24 | 10 | 6 | 3 | 4 | 1 | swarm | elemental-affinity, font-of-magic, shield, sleep |
| 393 | L1-083 | Rogue 1 | 21 | 0 | 0 | 5 | 8 | 8 | single | light-feet, poison-blade, sneak-training, vanish |
| 394 | L1-162 | Rogue 1 | 21 | 0 | 0 | 5 | 8 | 8 | single | light-feet, poison-blade, sneak-training, vanish |
| 395 | L1-292 | Rogue 1 | 21 | 0 | 0 | 5 | 8 | 8 | single | light-feet, poison-blade, sneak-training, vanish |
| 396 | L1-073 | Rogue 1 | 19 | 0 | 0 | 5 | 7 | 7 | single | light-feet, poison-blade, sneak-training, vanish |
| 397 | L1-302 | Rogue 1 | 19 | 0 | 0 | 5 | 7 | 7 | single | light-feet, poison-blade, sneak-training, vanish |
| 398 | L1-312 | Rogue 1 | 19 | 0 | 0 | 5 | 7 | 7 | single | light-feet, poison-blade, sneak-training, vanish |
| 399 | L1-148 | Bard 1 | 10 | 5 | 2 | 0 | 2 | 1 | duo | bardic-inspiration, faerie-fire, jack-of-all-trades, sleep |
| 400 | L1-378 | Bard 1 | 10 | 5 | 2 | 0 | 2 | 1 | duo | bardic-inspiration, faerie-fire, jack-of-all-trades, sleep |

### Level 3: บนสุด 20

| อันดับ | build | คลาส | คะแนน | swarm | pack | squad | duo | single | ถนัด | สกิลและวิธีใช้ |
|---|---|---|---|---|---|---|---|---|---|---|
| 1 | L3-132 | Rogue 3 | 198 | 41 | 40 | 38 | 37 | 42 | single | backstab, cut-throat, light-feet, poison-blade, riposte, rupture, sneak-training, throwing-knives, phantom |
| 2 | L3-390 | Fighter 3 | 192 | 42 | 41 | 39 | 37 | 33 | squad | action-surge, challenge, cleave, heavy-armor, riposte, second-wind, shield-bash, weapon-training, champion |
| 3 | L3-372 | Rogue 3 | 189 | 38 | 38 | 36 | 36 | 41 | single | backstab, blinding-powder, light-feet, poison-blade, riposte, rupture, sneak-training, vanish, venom |
| 4 | L3-030 | Fighter 3 | 188 | 41 | 41 | 39 | 35 | 32 | squad | action-surge, challenge, cleave, heavy-armor, power-strike, riposte, shield-bash, weapon-training, champion |
| 5 | L3-160 | Fighter 3 | 187 | 41 | 40 | 38 | 35 | 33 | squad | challenge, heavy-armor, power-strike, riposte, second-wind, shield-bash, weapon-training, breaker |
| 6 | L3-080 | Fighter 3 | 186 | 40 | 39 | 38 | 34 | 35 | squad | action-surge, challenge, heavy-armor, improved-critical, power-strike, riposte, second-wind, shield-bash, weapon-training, guardian |
| 7 | L3-110 | Fighter 3 | 186 | 40 | 40 | 36 | 37 | 33 | pack | challenge, heavy-armor, power-strike, riposte, second-wind, shield-bash, weapon-training, champion |
| 8 | L3-012 | Rogue 3 | 185 | 40 | 39 | 35 | 34 | 37 | single | backstab, cut-throat, light-feet, poison-blade, riposte, throwing-knives, vanish, cripple |
| 9 | L3-320 | Fighter 3 | 185 | 39 | 39 | 37 | 37 | 33 | squad | challenge, cleave, power-strike, riposte, second-wind, shield-bash, weapon-training, guardian |
| 10 | L3-382 | Rogue 3 | 185 | 36 | 37 | 34 | 36 | 42 | single | backstab, cut-throat, light-feet, poison-blade, riposte, rupture, sneak-training, throwing-knives, cripple |
| 11 | L3-252 | Rogue 3 | 184 | 37 | 37 | 33 | 35 | 42 | single | backstab, cut-throat, light-feet, poison-blade, riposte, rupture, sneak-training, throwing-knives, venom |
| 12 | L3-262 | Rogue 3 | 182 | 38 | 37 | 34 | 35 | 38 | single | backstab, cut-throat, light-feet, poison-blade, riposte, sneak-training, vanish, cripple |
| 13 | L3-102 | Rogue 3 | 181 | 38 | 38 | 37 | 37 | 31 | squad | backstab, cut-throat, light-feet, poison-blade, riposte, rupture, throwing-knives, venom |
| 14 | L3-300 | Fighter 3 | 181 | 41 | 39 | 36 | 35 | 30 | swarm | challenge, cleave, heavy-armor, improved-critical, power-strike, riposte, second-wind, shield-bash, weapon-training, guardian |
| 15 | L3-370 | Fighter 3 | 180 | 39 | 38 | 38 | 34 | 31 | squad | action-surge, challenge, heavy-armor, improved-critical, power-strike, riposte, second-wind, shield-bash, weapon-training, guardian |
| 16 | L3-256 | Cleric 3 | 179 | 40 | 39 | 33 | 34 | 33 | pack | cure-wounds, guiding-bolt, inflict-wounds, sacred-armor, spirit-guardians, spiritual-weapon, life |
| 17 | L3-392 | Rogue 3 | 179 | 40 | 39 | 36 | 35 | 29 | pack | backstab, cut-throat, light-feet, poison-blade, riposte, sneak-training, throwing-knives, vanish, phantom |
| 18 | L3-322 | Rogue 3 | 178 | 36 | 35 | 35 | 36 | 36 | single | backstab, blinding-powder, cut-throat, light-feet, riposte, throwing-knives, vanish, cripple |
| 19 | L3-142 | Rogue 3 | 177 | 37 | 36 | 32 | 33 | 39 | single | backstab, cut-throat, light-feet, poison-blade, riposte, rupture, sneak-training, vanish, phantom |
| 20 | L3-288 | Bard 3 | 177 | 41 | 40 | 35 | 35 | 26 | pack | bardic-inspiration, blade-flourish, cure-wounds, hold-person, sleep, thunderwave, swords |

### Level 3: ล่างสุด 20

| อันดับ | build | คลาส | คะแนน | swarm | pack | squad | duo | single | ถนัด | สกิลและวิธีใช้ |
|---|---|---|---|---|---|---|---|---|---|---|
| 381 | L3-195 | Cleric 1 / Bard 2 | 95 | 19 | 18 | 17 | 19 | 22 | single | bardic-inspiration, cure-wounds, disciple-of-life, faerie-fire, guiding-bolt, heroism, hold-person, sleep |
| 382 | L3-321 | Rogue 1 / Cleric 1 / Bard 1 | 95 | 19 | 18 | 18 | 20 | 20 | single | backstab, cure-wounds, cut-throat, disciple-of-life, faerie-fire, heroism, jack-of-all-trades, light-feet, vanish |
| 383 | L3-221 | Fighter 1 / Rogue 1 / Cleric 1 | 92 | 22 | 19 | 17 | 17 | 17 | swarm | backstab, bless, cleave, cut-throat, disciple-of-life, heavy-armor, poison-blade, sacred-armor, vanish |
| 384 | L3-343 | Rogue 1 / Cleric 1 / Bard 1 | 92 | 19 | 18 | 16 | 20 | 19 | single | bardic-inspiration, blade-flourish, bless, disciple-of-life, guiding-bolt, poison-blade, sacred-armor, sleep, sneak-training, vanish |
| 385 | L3-085 | Rogue 2 / Cleric 1 | 91 | 18 | 16 | 17 | 19 | 21 | single | bless, blinding-powder, cut-throat, disciple-of-life, inflict-wounds, light-feet, poison-blade, sacred-armor, vanish |
| 386 | L3-308 | Bard 3 | 91 | 21 | 18 | 15 | 17 | 20 | single | bardic-inspiration, blade-flourish, faerie-fire, heroism, hold-person, shield, sleep, valor |
| 387 | L3-064 | Sorcerer 3 | 90 | 19 | 18 | 16 | 18 | 19 | single | elemental-affinity, font-of-magic, hold-person, hypnotic-pattern, magic-missile, shield, sleep, heightened |
| 388 | L3-249 | Fighter 1 / Sorcerer 1 / Bard 1 | 89 | 20 | 18 | 15 | 19 | 17 | duo | blade-flourish, elemental-affinity, heavy-armor, heroism, jack-of-all-trades, power-strike, shield, shield-bash, sleep, weapon-training |
| 389 | L3-317 | Fighter 1 / Cleric 1 / Bard 1 | 89 | 19 | 16 | 16 | 19 | 19 | single | cure-wounds, disciple-of-life, faerie-fire, guiding-bolt, heavy-armor, inflict-wounds, power-strike, sacred-armor, sleep, weapon-training |
| 390 | L3-159 | Rogue 2 / Sorcerer 1 | 88 | 20 | 18 | 16 | 17 | 17 | single | backstab, cut-throat, elemental-affinity, font-of-magic, light-feet, magic-missile, poison-blade, sleep, vanish |
| 391 | L3-398 | Bard 3 | 87 | 18 | 16 | 17 | 19 | 17 | duo | bardic-inspiration, faerie-fire, heroism, hold-person, jack-of-all-trades, shield-bash, sleep, swords |
| 392 | L3-233 | Fighter 1 / Rogue 1 / Cleric 1 | 86 | 14 | 14 | 17 | 20 | 21 | single | bless, cut-throat, disciple-of-life, guiding-bolt, heavy-armor, inflict-wounds, light-feet, poison-blade, sacred-armor, shield-bash, sneak-training, weapon-training |
| 393 | L3-021 | Rogue 1 / Cleric 2 | 84 | 18 | 16 | 16 | 17 | 17 | single | backstab, bless, cut-throat, disciple-of-life, poison-blade, sacred-armor, spiritual-weapon, vanish |
| 394 | L3-098 | Bard 3 | 84 | 16 | 16 | 17 | 19 | 16 | duo | bardic-inspiration, bestow-curse, cure-wounds, faerie-fire, hold-person, jack-of-all-trades, sleep, valor |
| 395 | L3-268 | Bard 3 | 84 | 19 | 18 | 15 | 16 | 16 | single | bardic-inspiration, cut-throat, faerie-fire, heroism, jack-of-all-trades, sleep, swords |
| 396 | L3-155 | Rogue 1 / Sorcerer 1 / Cleric 1 | 75 | 15 | 15 | 15 | 16 | 14 | duo | burning-hands, cure-wounds, font-of-magic, guiding-bolt, light-feet, magic-missile, sacred-armor, shield, sneak-training, vanish |
| 397 | L3-381 | Rogue 1 / Bard 2 | 69 | 14 | 12 | 13 | 15 | 15 | single | cut-throat, faerie-fire, heroism, hold-person, jack-of-all-trades, light-feet, sleep, vanish |
| 398 | L3-061 | Rogue 1 / Sorcerer 1 / Cleric 1 | 62 | 10 | 10 | 11 | 15 | 16 | single | cure-wounds, cut-throat, disciple-of-life, font-of-magic, inflict-wounds, light-feet, magic-missile, shield, sleep, sneak-training |
| 399 | L3-318 | Bard 3 | 53 | 13 | 11 | 8 | 11 | 10 | single | bardic-inspiration, bestow-curse, faerie-fire, heroism, hold-person, jack-of-all-trades, sleep, valor |
| 400 | L3-238 | Bard 3 | 38 | 0 | 0 | 12 | 13 | 13 | single | bardic-inspiration, bestow-curse, cure-wounds, faerie-fire, heroism, shield, sleep, lore |

### Level 5: บนสุด 20

| อันดับ | build | คลาส | คะแนน | swarm | pack | squad | duo | single | ถนัด | สกิลและวิธีใช้ |
|---|---|---|---|---|---|---|---|---|---|---|
| 1 | L5-280 | Fighter 5 | 249 | 55 | 53 | 50 | 47 | 44 | squad | action-surge, challenge, cleave, heavy-armor, interceptor, riposte, second-wind, weapon-training, whirlwind, guardian |
| 2 | L5-228 | Bard 5 | 247 | 60 | 55 | 50 | 47 | 35 | swarm | bardic-inspiration, cure-wounds, greater-invisibility, heroism, jack-of-all-trades, riposte, sleep, thunderwave, valor |
| 3 | L5-218 | Bard 5 | 238 | 52 | 51 | 48 | 48 | 39 | squad | animate-objects, bardic-inspiration, cure-wounds, heroism, jack-of-all-trades, riposte, shatter, thunderwave, valor |
| 4 | L5-078 | Bard 5 | 237 | 60 | 55 | 47 | 42 | 33 | swarm | bardic-inspiration, blade-dance, blade-flourish, cure-wounds, faerie-fire, shatter, thunderwave, valor |
| 5 | L5-108 | Bard 5 | 233 | 58 | 52 | 46 | 41 | 36 | swarm | blade-flourish, greater-invisibility, heroism, jack-of-all-trades, shatter, shield, thunderwave, valor |
| 6 | L5-300 | Fighter 5 | 233 | 48 | 50 | 45 | 46 | 44 | pack | action-surge, execute, extra-attack, improved-critical, power-strike, riposte, second-wind, shield-bash, weapon-training, champion |
| 7 | L5-018 | Bard 5 | 232 | 58 | 54 | 46 | 41 | 33 | swarm | bardic-inspiration, blade-flourish, cure-wounds, faerie-fire, greater-invisibility, heroism, jack-of-all-trades, second-wind, swords |
| 8 | L5-310 | Fighter 5 | 230 | 50 | 49 | 44 | 43 | 44 | pack | action-surge, challenge, cleave, power-strike, riposte, second-wind, breaker |
| 9 | L5-260 | Fighter 5 | 229 | 49 | 47 | 46 | 41 | 46 | single | action-surge, challenge, cleave, heavy-armor, interceptor, power-strike, riposte, shield-bash, weapon-training, champion |
| 10 | L5-390 | Fighter 5 | 229 | 52 | 50 | 44 | 45 | 38 | pack | challenge, extra-attack, heavy-armor, improved-critical, interceptor, power-strike, riposte, second-wind, shield-bash, weapon-training, whirlwind, champion |
| 11 | L5-040 | Fighter 5 | 228 | 51 | 50 | 44 | 46 | 37 | pack | challenge, execute, heavy-armor, interceptor, power-strike, riposte, second-wind, shield-bash, weapon-training, champion |
| 12 | L5-152 | Rogue 5 | 228 | 46 | 46 | 44 | 44 | 48 | single | backstab, light-feet, poison-blade, riposte, rupture, shadow-step, sneak-training, uncanny-dodge, vanish, phantom |
| 13 | L5-120 | Fighter 5 | 226 | 53 | 50 | 45 | 43 | 35 | swarm | challenge, cleave, heavy-armor, improved-critical, interceptor, riposte, second-wind, shield-bash, weapon-training, whirlwind, breaker |
| 14 | L5-210 | Fighter 5 | 226 | 53 | 50 | 44 | 43 | 36 | swarm | challenge, cleave, heavy-armor, improved-critical, interceptor, riposte, second-wind, shield-bash, weapon-training, guardian |
| 15 | L5-250 | Fighter 5 | 224 | 48 | 48 | 44 | 44 | 40 | pack | action-surge, challenge, heavy-armor, improved-critical, interceptor, power-strike, riposte, second-wind, shield-bash, weapon-training, champion |
| 16 | L5-010 | Fighter 5 | 223 | 47 | 46 | 45 | 43 | 42 | squad | action-surge, challenge, execute, heavy-armor, improved-critical, interceptor, power-strike, riposte, shield-bash, weapon-training, guardian |
| 17 | L5-130 | Fighter 5 | 223 | 50 | 48 | 43 | 44 | 38 | pack | challenge, extra-attack, heavy-armor, improved-critical, power-strike, riposte, second-wind, shield-bash, weapon-training, whirlwind, guardian |
| 18 | L5-150 | Fighter 5 | 222 | 47 | 47 | 45 | 45 | 38 | squad | action-surge, challenge, cleave, execute, heavy-armor, power-strike, riposte, guardian |
| 19 | L5-320 | Fighter 5 | 222 | 49 | 48 | 44 | 44 | 37 | pack | challenge, heavy-armor, improved-critical, power-strike, riposte, second-wind, shield-bash, weapon-training, whirlwind, guardian |
| 20 | L5-375 | Fighter 4 / Cleric 1 | 222 | 52 | 48 | 44 | 43 | 35 | swarm | challenge, cleave, disciple-of-life, improved-critical, riposte, sacred-armor, second-wind, shield-bash, weapon-training, whirlwind, champion |

### Level 5: ล่างสุด 20

| อันดับ | build | คลาส | คะแนน | swarm | pack | squad | duo | single | ถนัด | สกิลและวิธีใช้ |
|---|---|---|---|---|---|---|---|---|---|---|
| 381 | L5-365 | Fighter 1 / Rogue 2 / Bard 2 | 136 | 28 | 27 | 25 | 29 | 27 | duo | bardic-inspiration, blade-flourish, blinding-powder, heavy-armor, heroism, light-feet, poison-blade, shield-bash, sleep, sneak-training, weapon-training |
| 382 | L5-047 | Fighter 1 / Cleric 4 | 135 | 28 | 26 | 25 | 30 | 26 | duo | bless, disciple-of-life, guiding-bolt, heavy-armor, hold-person, power-strike, sacred-armor, shield-bash, spiritual-weapon, weapon-training, protection |
| 383 | L5-361 | Rogue 1 / Sorcerer 2 / Cleric 2 | 134 | 30 | 26 | 26 | 27 | 25 | duo | bless, burning-hands, cut-throat, disciple-of-life, elemental-affinity, font-of-magic, hold-person, magic-missile, sacred-armor, sleep, sneak-training |
| 384 | L5-379 | Rogue 4 / Cleric 1 | 134 | 28 | 27 | 24 | 27 | 28 | single | backstab, bless, blinding-powder, cut-throat, inflict-wounds, light-feet, sacred-armor, sneak-training, throwing-knives, uncanny-dodge, cripple |
| 385 | L5-045 | Fighter 1 / Sorcerer 2 / Cleric 2 | 133 | 32 | 28 | 26 | 26 | 21 | swarm | bless, burning-hands, disciple-of-life, font-of-magic, heavy-armor, hold-person, sacred-armor, second-wind, shield, sleep, weapon-training |
| 386 | L5-136 | Cleric 5 | 133 | 28 | 26 | 24 | 27 | 28 | single | bless, death-ward, disciple-of-life, guiding-bolt, hold-person, revivify, sacred-armor, spiritual-weapon, life |
| 387 | L5-399 | Rogue 3 / Cleric 2 | 133 | 28 | 27 | 24 | 26 | 28 | single | backstab, blinding-powder, cut-throat, disciple-of-life, guiding-bolt, inflict-wounds, sacred-armor, sneak-training, vanish, venom |
| 388 | L5-098 | Bard 5 | 132 | 28 | 24 | 23 | 25 | 32 | single | bardic-inspiration, blade-flourish, faerie-fire, heroism, hold-person, hypnotic-pattern, jack-of-all-trades, sleep, lore |
| 389 | L5-029 | Fighter 3 / Sorcerer 1 / Cleric 1 | 129 | 30 | 27 | 22 | 25 | 25 | single | action-surge, challenge, elemental-affinity, font-of-magic, heavy-armor, magic-missile, power-strike, sacred-armor, second-wind, shield, champion |
| 390 | L5-173 | Fighter 2 / Bard 3 | 129 | 27 | 25 | 24 | 27 | 26 | single | action-surge, challenge, faerie-fire, heavy-armor, jack-of-all-trades, power-strike, shield-bash, sleep, weapon-training, valor |
| 391 | L5-381 | Rogue 3 / Cleric 2 | 128 | 25 | 23 | 23 | 25 | 32 | single | backstab, bless, cut-throat, disciple-of-life, guiding-bolt, hold-person, light-feet, poison-blade, sacred-armor, sneak-training, venom |
| 392 | L5-061 | Rogue 2 / Sorcerer 2 / Cleric 1 | 124 | 25 | 25 | 24 | 25 | 25 | single | burning-hands, cut-throat, disciple-of-life, elemental-affinity, font-of-magic, guiding-bolt, inflict-wounds, light-feet, magic-missile, sacred-armor, sleep |
| 393 | L5-107 | Fighter 2 / Rogue 1 / Cleric 2 | 123 | 25 | 24 | 24 | 25 | 25 | single | bless, challenge, cure-wounds, disciple-of-life, guiding-bolt, heavy-armor, power-strike, sacred-armor, shield-bash, sneak-training, weapon-training |
| 394 | L5-067 | Cleric 2 / Bard 3 | 120 | 20 | 24 | 24 | 26 | 26 | single | bardic-inspiration, bless, disciple-of-life, faerie-fire, guiding-bolt, heroism, hold-person, sacred-armor, sleep, swords |
| 395 | L5-149 | Fighter 1 / Sorcerer 3 / Cleric 1 | 109 | 24 | 22 | 21 | 22 | 20 | duo | cleave, elemental-affinity, guiding-bolt, heavy-armor, hypnotic-pattern, scorching-ray, shield, sleep, weapon-training, twinned |
| 396 | L5-269 | Rogue 2 / Sorcerer 3 | 107 | 21 | 22 | 21 | 22 | 21 | single | cut-throat, elemental-affinity, font-of-magic, hold-person, light-feet, scorching-ray, shield, sleep, sneak-training, throwing-knives, quickened |
| 397 | L5-325 | Rogue 3 / Sorcerer 2 | 96 | 24 | 21 | 18 | 18 | 15 | swarm | backstab, blinding-powder, cut-throat, elemental-affinity, font-of-magic, rupture, sleep, vanish, phantom |
| 398 | L5-144 | Sorcerer 5 | 77 | 17 | 16 | 15 | 16 | 13 | duo | elemental-affinity, font-of-magic, greater-invisibility, hold-monster, hold-person, hypnotic-pattern, shield, sleep, twinned |
| 399 | L5-048 | Bard 5 | 57 | 12 | 11 | 10 | 12 | 12 | single | bardic-inspiration, bestow-curse, faerie-fire, greater-invisibility, hold-person, hypnotic-pattern, jack-of-all-trades, sleep, swords |
| 400 | L5-028 | Bard 5 | 50 | 0 | 0 | 14 | 19 | 17 | duo | bardic-inspiration, faerie-fire, greater-invisibility, hold-person, hypnotic-pattern, jack-of-all-trades, poison-blade, sleep, valor |

### Level 10: บนสุด 20

| อันดับ | build | คลาส | คะแนน | swarm | pack | squad | duo | single | ถนัด | สกิลและวิธีใช้ |
|---|---|---|---|---|---|---|---|---|---|---|
| 1 | L10-061 | Rogue 5 / Bard 5 | 301 | 71 | 66 | 60 | 55 | 49 | swarm | backstab, bardic-inspiration, blade-flourish, cure-wounds, greater-invisibility, jack-of-all-trades, light-feet, poison-blade, sneak-training, throwing-knives, uncanny-dodge, venom, valor |
| 2 | L10-280 | Fighter 10 | 296 | 68 | 63 | 57 | 56 | 52 | swarm | action-surge, challenge, cleave, extra-attack, heavy-armor, improved-critical, interceptor, riposte, second-wind, weapon-training, whirlwind, guardian, breaker |
| 3 | L10-398 | Bard 10 | 288 | 69 | 63 | 58 | 55 | 43 | swarm | bardic-inspiration, blade-flourish, cure-wounds, encore, heroism, jack-of-all-trades, prismatic-spray, regenerate, thunderwave, swords, lore |
| 4 | L10-000 | Fighter 10 | 286 | 62 | 59 | 55 | 54 | 56 | single | action-surge, execute, heavy-armor, interceptor, power-strike, riposte, shield-bash, survivor, whirlwind, breaker, guardian |
| 5 | L10-190 | Fighter 10 | 286 | 65 | 61 | 55 | 53 | 52 | swarm | battle-cry, bulwark, cleave, heavy-armor, interceptor, power-strike, riposte, second-wind, survivor, breaker, guardian |
| 6 | L10-246 | Cleric 10 | 285 | 63 | 62 | 58 | 55 | 47 | pack | cure-wounds, disciple-of-life, fire-storm, flame-strike, guiding-bolt, holy-aura, mass-cure-wounds, sacred-armor, life, protection |
| 7 | L10-138 | Bard 10 | 284 | 70 | 65 | 57 | 52 | 40 | swarm | bardic-inspiration, blade-flourish, cure-wounds, faerie-fire, jack-of-all-trades, regenerate, sleep, thunderwave, swords, lore |
| 8 | L10-367 | Cleric 3 / Bard 7 | 284 | 63 | 61 | 56 | 55 | 49 | pack | animate-objects, bardic-inspiration, cure-wounds, disciple-of-life, encore, guiding-bolt, inflict-wounds, jack-of-all-trades, sacred-armor, shatter, thunderwave, life, lore, valor |
| 9 | L10-028 | Bard 10 | 282 | 70 | 63 | 56 | 53 | 40 | swarm | bardic-inspiration, blade-flourish, cure-wounds, encore, faerie-fire, hold-monster, jack-of-all-trades, regenerate, thunderwave, lore, valor |
| 10 | L10-361 | Rogue 5 / Bard 5 | 282 | 60 | 57 | 53 | 52 | 60 | single | backstab, bardic-inspiration, blinding-powder, cure-wounds, heroism, jack-of-all-trades, light-feet, thunderwave, uncanny-dodge, vanish, cripple, swords |
| 11 | L10-298 | Bard 10 | 281 | 62 | 61 | 57 | 56 | 45 | pack | bardic-inspiration, blade-flourish, encore, greater-invisibility, hold-person, jack-of-all-trades, regenerate, sleep, thunderwave, lore, valor |
| 12 | L10-391 | Fighter 6 / Bard 4 | 281 | 64 | 61 | 55 | 52 | 49 | swarm | blade-flourish, cleave, heavy-armor, heroism, interceptor, power-strike, second-wind, shield-bash, weapon-training, guardian, swords |
| 13 | L10-287 | Fighter 6 / Rogue 4 | 279 | 65 | 61 | 55 | 53 | 45 | swarm | action-surge, backstab, extra-attack, heavy-armor, improved-critical, interceptor, light-feet, poison-blade, riposte, second-wind, shield-bash, uncanny-dodge, weapon-training, breaker, venom |
| 14 | L10-150 | Fighter 10 | 278 | 63 | 60 | 54 | 55 | 46 | swarm | battle-cry, challenge, extra-attack, heavy-armor, improved-critical, interceptor, power-strike, riposte, second-wind, shield-bash, survivor, weapon-training, champion, guardian |
| 15 | L10-041 | Cleric 4 / Bard 6 | 277 | 66 | 60 | 54 | 52 | 45 | swarm | bardic-inspiration, blade-flourish, bless, cure-wounds, disciple-of-life, encore, faerie-fire, heroism, jack-of-all-trades, sacred-armor, thunderwave, light, lore |
| 16 | L10-063 | Sorcerer 4 / Bard 6 | 277 | 64 | 61 | 58 | 54 | 40 | swarm | blade-flourish, burning-hands, cure-wounds, elemental-affinity, greater-invisibility, jack-of-all-trades, shatter, thunderwave, heightened, swords |
| 17 | L10-147 | Cleric 3 / Bard 7 | 277 | 68 | 64 | 54 | 51 | 40 | swarm | bardic-inspiration, blade-flourish, cure-wounds, disciple-of-life, encore, faerie-fire, greater-invisibility, hypnotic-pattern, jack-of-all-trades, sacred-armor, sleep, light, lore, swords |
| 18 | L10-008 | Bard 10 | 276 | 67 | 63 | 56 | 50 | 40 | swarm | bardic-inspiration, blade-dance, blade-flourish, cure-wounds, encore, faerie-fire, greater-invisibility, jack-of-all-trades, regenerate, valor, swords |
| 19 | L10-070 | Fighter 10 | 276 | 64 | 60 | 53 | 54 | 45 | swarm | battle-cry, challenge, extra-attack, heavy-armor, improved-critical, interceptor, riposte, second-wind, shield-bash, sunder-armor, survivor, weapon-training, breaker, guardian |
| 20 | L10-180 | Fighter 10 | 276 | 61 | 58 | 52 | 55 | 50 | swarm | execute, heavy-armor, improved-critical, power-strike, riposte, second-wind, shield-bash, sunder-armor, weapon-training, breaker, guardian |

### Level 10: ล่างสุด 20

| อันดับ | build | คลาส | คะแนน | swarm | pack | squad | duo | single | ถนัด | สกิลและวิธีใช้ |
|---|---|---|---|---|---|---|---|---|---|---|
| 381 | L10-241 | Fighter 3 / Sorcerer 3 / Bard 4 | 184 | 42 | 38 | 33 | 37 | 34 | duo | elemental-affinity, font-of-magic, heavy-armor, hold-person, hypnotic-pattern, jack-of-all-trades, magic-missile, second-wind, shield-bash, sleep, weapon-training, guardian, heightened, swords |
| 382 | L10-009 | Rogue 5 / Sorcerer 5 | 183 | 36 | 37 | 36 | 38 | 36 | single | blinding-powder, burning-hands, cut-throat, elemental-affinity, font-of-magic, poison-blade, scorching-ray, sneak-training, vanish, cripple, twinned |
| 383 | L10-035 | Rogue 4 / Sorcerer 3 / Cleric 3 | 183 | 37 | 36 | 34 | 36 | 40 | single | bless, burning-hands, cut-throat, disciple-of-life, elemental-affinity, font-of-magic, light-feet, poison-blade, sacred-armor, scorching-ray, uncanny-dodge, vanish, phantom, heightened, protection |
| 384 | L10-387 | Rogue 6 / Sorcerer 4 | 182 | 37 | 35 | 33 | 35 | 42 | single | backstab, font-of-magic, light-feet, magic-missile, reliable-talent, scorching-ray, shadow-step, sneak-training, throwing-knives, vanish, venom, heightened |
| 385 | L10-253 | Rogue 5 / Sorcerer 3 / Cleric 2 | 181 | 42 | 39 | 34 | 34 | 32 | swarm | backstab, blinding-powder, cut-throat, disciple-of-life, font-of-magic, light-feet, sacred-armor, shield, sneak-training, throwing-knives, vanish, venom, twinned |
| 386 | L10-159 | Fighter 3 / Sorcerer 7 | 180 | 35 | 35 | 35 | 37 | 38 | single | elemental-affinity, font-of-magic, heavy-armor, hold-monster, hold-person, hypnotic-pattern, improved-critical, magic-missile, power-strike, sleep, weapon-training, champion, twinned, quickened |
| 387 | L10-178 | Bard 10 | 179 | 27 | 32 | 38 | 40 | 42 | single | bardic-inspiration, bestow-curse, cure-wounds, encore, faerie-fire, glibness, heroism, jack-of-all-trades, phantasmal-killer, lore, valor |
| 388 | L10-354 | Sorcerer 10 | 175 | 28 | 28 | 36 | 43 | 40 | duo | disintegrate, elemental-affinity, font-of-magic, greater-invisibility, hold-person, hypnotic-pattern, shield, sleep, heightened, twinned |
| 389 | L10-288 | Bard 10 | 172 | 26 | 30 | 38 | 38 | 40 | single | bardic-inspiration, bestow-curse, cure-wounds, encore, faerie-fire, hypnotic-pattern, irresistible-dance, phantasmal-killer, swords, lore |
| 390 | L10-333 | Cleric 6 / Bard 4 | 171 | 29 | 32 | 37 | 39 | 34 | duo | bardic-inspiration, bless, cure-wounds, faerie-fire, hold-person, jack-of-all-trades, revivify, sacred-armor, sleep, life, swords |
| 391 | L10-213 | Rogue 4 / Sorcerer 6 | 170 | 38 | 34 | 32 | 34 | 32 | single | blinding-powder, cut-throat, elemental-affinity, font-of-magic, greater-invisibility, light-feet, magic-missile, shield, sleep, sneak-training, uncanny-dodge, phantom, heightened |
| 392 | L10-364 | Sorcerer 10 | 168 | 33 | 32 | 32 | 34 | 37 | single | elemental-affinity, font-of-magic, greater-invisibility, hold-monster, hypnotic-pattern, scorching-ray, shield, sleep, heightened, quickened |
| 393 | L10-357 | Rogue 4 / Sorcerer 4 / Cleric 2 | 161 | 35 | 33 | 32 | 31 | 30 | squad | cut-throat, disciple-of-life, elemental-affinity, hold-person, light-feet, magic-missile, rupture, sacred-armor, shield, sleep, uncanny-dodge, phantom, quickened |
| 394 | L10-299 | Rogue 5 / Bard 5 | 160 | 31 | 31 | 32 | 34 | 32 | single | blinding-powder, cut-throat, faerie-fire, hold-person, light-feet, poison-blade, sleep, sneak-training, venom, valor |
| 395 | L10-109 | Fighter 3 / Sorcerer 7 | 156 | 28 | 31 | 29 | 36 | 32 | duo | burning-hands, challenge, elemental-affinity, font-of-magic, hold-person, hypnotic-pattern, shield-bash, sleep, weapon-training, champion, twinned, quickened |
| 396 | L10-088 | Bard 10 | 136 | 25 | 26 | 27 | 31 | 27 | duo | bardic-inspiration, bestow-curse, encore, greater-invisibility, heroism, hold-monster, jack-of-all-trades, regenerate, sleep, swords, lore |
| 397 | L10-119 | Sorcerer 4 / Cleric 6 | 126 | 23 | 24 | 27 | 27 | 25 | squad | bless, death-ward, disciple-of-life, elemental-affinity, hold-person, revivify, sacred-armor, shield, sleep, heightened, life |
| 398 | L10-058 | Bard 10 | 115 | 0 | 0 | 38 | 38 | 39 | single | bardic-inspiration, bestow-curse, encore, glibness, greater-invisibility, heroism, jack-of-all-trades, phantasmal-killer, sleep, lore, valor |
| 399 | L10-104 | Sorcerer 10 | 107 | 22 | 20 | 20 | 25 | 20 | duo | elemental-affinity, font-of-magic, greater-invisibility, hold-monster, hold-person, hypnotic-pattern, shield, sleep, twinned, quickened |
| 400 | L10-368 | Bard 10 | 93 | 0 | 1 | 29 | 33 | 30 | duo | bardic-inspiration, cure-wounds, encore, faerie-fire, greater-invisibility, heroism, hold-person, jack-of-all-trades, regenerate, valor, lore |

