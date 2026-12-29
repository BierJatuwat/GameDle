# tag และกลุ่มเหตุการณ์

ไอเทม สกิล และอาชีพอ้างถึงสิ่งที่เกิดในไฟต์ด้วยประโยคเดียว:

> เมื่อ **[เหตุการณ์]** + เฉพาะ **[tag]** → **[ผล]**

คำกว้างคลุมคำแคบเสมอ ทะเบียนอยู่ที่ `data/definitions/shared/tags.json` และ `events.json` (เจ้าของคือ node contracts)

## tag

แต่ละ tag มี `id`, `axis`, ชื่อไทย, คำอธิบาย และ `in` (แม่ 0 ตัวขึ้นไป ต้องอยู่หมวดเดียวกัน) id ซ้ำได้ข้ามหมวด เวลาอ้างใน filter ให้เขียน `หมวด:id`

| หมวด | ค่า | ต่อดาเมจ | ที่มา |
|---|---|---|---|
| `actor` | `self`, `companion`, `summon`, `enemy` | 1 | อ่านเอง |
| `source` | `direct` ⊃ (`basic`, `skill`), `proc`, `overTime`, `area`, `reflect` | 1 | อ่านเอง |
| `kind` | `physical`, `spell` | 1 | `tags` ของสกิล |
| `power` | `pAtk`, `mAtk` | 1 | พลังที่ใช้จริง |
| `element` | `untyped`, `elemental` ⊃ (`fire`, `cold`, `lightning`, `radiant`, `necrotic`, `thunder`, `force`, `psychic`, `poison`) | 1 ขึ้นไป | `tags` ของสกิล หรือ `element` ของ effect ดาเมจก้อนนั้น |
| `spread` | `single`, `multi` | 1 | รูปร่างของท่าที่ใช้จริง |
| `reach` | `melee` (ระยะ 0–1), `ranged` | 1 | ระยะของท่าที่ใช้จริง |
| `role` | `attack` ⊃ (`aoeDamage`, `singleDamage`, `finisher`) และหมวดสกิลอื่น | 0–1 | `category` (ตีปกติไม่มี) |
| `weapon` | กลุ่มอาวุธใน `weapons.json` | 1 | อาวุธที่ถือ |
| `class` | ชื่อคลาสตัวเล็ก | 0 ขึ้นไป | `classes` ของสกิล |
| `keyword` | ยังว่าง | 0 ขึ้นไป | `tags` ของสกิล |
| `flag` | `critical`, `shielded`, `redirected` | 0 ขึ้นไป | ผลของครั้งนั้น |
| `status` | `control` ⊃ `disabled`, `weakened`, `damaging`, `helpful` แล้วจึงเป็นชื่อสถานะ | – | สถานะที่ติด |

- `disabled` = `stun`, `knockdown`, `hold`, `sleep`, `daze`, `dance` · `control` อื่น = `root`, `taunt`
- `weakened` = `slow`, `blind`, `curse`, `exposed`, `deathMark` · `damaging` = `poison`, `bleed`, `burn`, `phantasm` · `helpful` = `stealth`
- สกิลที่ทำดาเมจและไม่ได้บอกธาตุ ตัวโหลดเติม `untyped` ให้ (จุดเดียว ใน `GameData`)
- ฮีล โล่ และการใช้สกิลมีเฉพาะหมวดที่มีความหมาย: ใครทำ, เกิดจากอะไร, ประเภท, หน้าที่, คลาส, อาวุธ, แนวสกิล

### แต่ละทางของดาเมจ

| ทาง | `source` | หมายเหตุ |
|---|---|---|
| ตีปกติ | `basic` | `kind` ตามพลังที่ใช้, `untyped`, `single` |
| สกิลที่ใช้เอง รวมฆ่าทันทีและตัวเรียก | `skill` | |
| ผลจาก trigger | `proc` | tag ของสกิลเจ้าของผล |
| พื้นที่บนพื้น | `area` | |
| ดาเมจต่อเนื่อง และหลับที่ดูด HP | `overTime` | ธาตุตามสถานะ: burn=fire, poison=poison, bleed=untyped, phantasm=psychic |
| สะท้อน | `reflect` | หมวดอื่นตามดาเมจต้นทาง `actor` คือผู้สะท้อน |
| รับแทนเพื่อน | เดิม | tag เดิม + `redirected` |

## เหตุการณ์

`view` ใน `events.json` บอกว่าใครได้ยิน: ผู้ทำ (`doer`), ผู้ถูกทำ (`receiver`) หรือทั้งคู่ (`any`) trigger ใส่ `"view"` เองเพื่อฟังอีกด้านได้ เช่น `cast` + `"view": "receiver"` = เมื่อถูกร่ายใส่

| กลุ่ม | ลูก | หมายเหตุ |
|---|---|---|
| `damageTaken` | `hitTaken` (ตีหรือสกิลตรงๆ), `hpLost` (HP ลดจริง) | ครั้งละหนึ่งต่อดาเมจหนึ่งก้อน |
| `damageDealt` | `hit` | |
| `cast` | – | แยกด้วย `kind` และ `role` |
| `helped` | `healed`, `shielded`, `buffed` (modifier จากฝ่ายเดียวกัน) | |
| `statusGained`, `statusInflicted` | – | แยกด้วยหมวด `status` |
| `defended` | `evade` ⊃ `meleeEvade`, `shieldAbsorb` | |
| `shieldBreak`, `miss`, `attacked` | – | `attacked` = การโจมตีตรง โดนหรือพลาด |
| `fallen` | `kill`, `allyDeath`, `selfDeath` | |
| `hpPaid` | – | |

นิยาม:
- โล่รับไว้หมด: `damageTaken` และ `shieldAbsorb` แต่ไม่ใช่ `hpLost`
- หลบได้หรือตีพลาด: ไม่ใช่ `damageTaken`
- จ่าย HP เอง: `hpPaid` เท่านั้น
- ดาเมจต่อเนื่องและพื้นที่: `damageTaken` แต่ไม่ใช่ `hitTaken`
- ตัวเรียกหมดเวลา: ไม่ใช่ `damageTaken` และไม่ใช่ `kill`
- `hit` เกิดตามพฤติกรรมเดิม จึงรวมดาเมจจาก trigger และจากพื้นที่ด้วย ถ้าต้องการเฉพาะตีตรงให้กรอง `source:direct`
- trigger ตัวเดียวตอบเหตุการณ์หนึ่งครั้งได้ครั้งเดียว แม้ตรงทั้งแม่และลูก

## เขียน trigger

```json
{"type": "trigger", "on": "damageTaken", "view": "receiver",
 "filter": {"all": ["element:elemental"], "any": [], "none": ["source:overTime"]},
 "internalCooldownMs": 1000, "effects": [ ... ]}
```

ฮีล โล่ และ modifier ที่ลงตัวเอง ลงผู้ถือ trigger ผลอื่นลงอีกฝ่าย

## ตัวอย่าง 10 ประโยค

| ประโยค | `on` | `filter` |
|---|---|---|
| เมื่อได้รับดาเมจ ได้โล่ | `damageTaken` | – |
| เมื่อ HP ลดจากไฟ | `hpLost` | `element:fire` |
| เมื่อตีโดนด้วยสกิลเวท | `hit` | `source:skill`, `kind:spell` |
| เมื่อทำดาเมจธาตุใดก็ได้ | `damageDealt` | `element:elemental` |
| เมื่อคริติคอลระยะประชิด | `hit` | `flag:critical`, `reach:melee` |
| เมื่อทำให้ศัตรูถูกลดทอน | `statusInflicted` | `status:weakened` |
| เมื่อตัวเองถูกคุม | `statusGained` | `status:control` |
| เมื่อใช้สกิลโจมตีหลายเป้า | `cast` | `role:attack` (การใช้สกิลยังไม่มี `spread`) |
| เมื่อได้รับฮีลจากคู่หู | `healed` | `actor:companion` |
| เมื่อเพื่อนล้ม | `allyDeath` | – |

## วิธีเพิ่ม

| สิ่งที่เพิ่ม | แก้ข้อมูลอย่างเดียว | ต้องแก้โค้ด |
|---|---|---|
| ธาตุ | เพิ่มใน `tags.json` หมวด `element` ใต้ `elemental` แล้วเขียนใน `tags` ของสกิล | ให้ผู้เล่นเลือกได้: ใส่ `selectable` (ข้อมูล) · ให้ตัวสุ่ม build ของ Sim เลือกด้วย: `BuildGenerator` |
| กลุ่มของธาตุ สถานะ หรือ tag อื่น | เพิ่ม tag แม่แล้วใส่ใน `in` | – |
| แนวสกิล | เพิ่มใน `tags.json` หมวด `keyword` แล้วเขียนใน `tags` ของสกิล | ให้มีพฤติกรรมของตัวเอง: handler ใน engine |
| หมวด tag ที่กรอกเอง | เพิ่มใน `axes` (`filled`) | – |
| สถานะ | – | `StatusId` (contracts), `StatusRules` และผลใน engine, ข้อความใน web, และ tag หมวด `status` |
| กลุ่มเหตุการณ์ครอบของเดิม | เพิ่มใน `events.json` แล้วใส่ใน `in` ของลูก พร้อม `view` | – |
| เหตุการณ์ใหม่ที่ยังไม่มีใครยิง | ทะเบียนใน `events.json` | เรียก `Raise` ใน `Battle.Events.cs` ที่จุดเกิด |
| สกิล | นิยาม + แถว CSV ถ้าใช้ effect ที่มีอยู่ | พฤติกรรมใหม่: `IEffectHandler` ใน engine |
| อาชีพ | คลาสสถิติและสกิล | `ClassId` (contracts), หน้าเว็บ และตัวสุ่ม build · tag หมวด `class` เกิดเอง |

ตัวอย่างข้อมูลที่โหลดและสู้ได้โดยไม่แก้โค้ด: `tests/fixtures/future/`

## ดูและตรวจ

- การ์ดสกิลในหน้าจัด build แสดง tag ของท่าพื้นฐาน ส่วนท่าตามอาวุธและ awake ดูจาก replay
- ใน replay กดบรรทัดดาเมจเพื่อดู tag ของครั้งนั้น
- `BattleInput.Observer` ได้รับทุกเหตุการณ์ที่ trigger ฟังได้ ใช้ใน test

## อาวุธ (งาน 32)
หมวด `weapon` มีชนิดอาวุธ: `dagger`, `sword`, `greatsword`, `spear`, `hammer`, `scepter` (นับใน `melee`), `bow` (ใน `ranged`), `wand`, `staff` (ใน `magic`)
การตีปกติของดาบใหญ่และหอกเป็น `spread:multi` เสมอ

## อะไรนับเป็นตีปกติ
`source:basic` คือการตีปกติ รวมเป้ารองและมือรอง สกิลที่ใช้เองและสกิลที่ไอเทมออกให้ไม่นับ (ดู `docs/items/09-items.md`)
