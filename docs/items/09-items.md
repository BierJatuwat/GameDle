# 09 ไอเทม

นิยามอยู่ใน `data/definitions/items/` ตัวเลขอยู่ใน `data/balance/items/*.csv`
นิยามผิดจะโหลดไม่ผ่าน พร้อมบอกไฟล์ id และช่องที่ผิด

## กติกา

### ช่อง ประเภท ระดับ
- ช่องอยู่ใน `slots.json`: `weapon`, `offhand`, `head`, `chest`, `legs`, `feet`, `accessory` (2 ตำแหน่ง ใช้กุญแจ `accessory:1`, `accessory:2`)
- ประเภทอยู่ใน `kinds.json`

| ประเภท | แถวที่นิยาม | วิธีออก |
|---|---|---|
| `common` | 6 | `rolled`: ได้จำนวนแถวตามระดับ |
| `set` | 4 | `all`: ได้ครบทุกแถว |
| `unique` | 6 | `all` |

- ระดับของ `common` อยู่ใน `tiers.json` (1–5 แถว) โอกาสอยู่ใน CSV
- แถวแบ่งกลุ่มตาม `groups.json` (`normal`, `rare`) น้ำหนักของกลุ่มอยู่ใน CSV

### การสุ่มชิ้น
ลำดับตายตัว: ระดับ → แถว (ถ่วงน้ำหนัก ไม่ซ้ำ) → ค่าประจำตัว → ค่าของแถว
- ค่าประจำตัวเหวี่ยง ±5% เท่าๆ กัน
- ค่าของแถวออกค่าสูงยาก ให้ `p` = ตำแหน่งสุ่ม 0–9999 และ `n` = จำนวนขั้นจาก `min` ถึง `max`: `p ≥ 9800` ได้ `max` ไม่งั้นได้ขั้นที่ `floor(n × p² / 9800²)`

ชิ้นที่ผู้เล่นถือ (`ItemInstance`) เก็บ **ตำแหน่งสุ่ม ไม่เก็บค่าจริง** ปรับตัวเลขภายหลังแล้วของเดิมเปลี่ยนตาม

```json
"equipment": {
  "accessory:1": {
    "formatVersion": 1, "uid": "ember-ring-7", "item": "ember-ring", "tier": 2,
    "base": [5000],
    "rows": [{"row": "int", "position": 120}, {"row": "proc", "position": 9999}],
    "extras": []
  }
}
```

### การใส่
ชิ้นที่ใส่ไม่ได้ยังอยู่ใน build แต่ไม่มีผล พร้อมรหัสบอกเหตุ

| รหัส | เหตุ |
|---|---|
| `UNKNOWN_SLOT`, `WRONG_SLOT` | ไม่มีช่องนี้ หรือใส่ผิดช่อง |
| `UNKNOWN_ITEM`, `UNKNOWN_ROW` | นิยามหายไปจากเกม |
| `DAMAGED_ITEM` | จำนวนแถวหรือค่าไม่ตรงนิยาม |
| `REQUIREMENT_NOT_MET` | `requires` ดูจากแต้ม stat ที่ผู้เล่นลงเอง ไม่นับ stat จากไอเทม |
| `TWO_HANDED` | อาวุธสองมือกินช่อง `offhand` |
| `OFFHAND_NOT_ALLOWED` | อาวุธในช่องมือรองที่ build ยังถือคู่ไม่ได้ ข้อความบอกว่าขาดอะไร |
| `DUPLICATE_ITEM` | `defId` เดียวกันใส่ 2 ตำแหน่งไม่ได้ |

อาวุธสองมือ: ตัวเลขในแถว `stat`, `flat`, `modifier`, `capacity` เป็น 2 เท่า `skillLevel` +1 ที่เหลือไม่เปลี่ยน (กฎอยู่ใน `rolls.json`)

### เลเวลสกิลและความจุ
- เลเวลที่ใช้ = เลเวลตามขั้น upcast ที่เลือก + โบนัสจากไอเทม เกิน 20 ได้
- โบนัสที่เลือกด้วย `tags` เพิ่มเฉพาะสกิลที่เรียนแล้ว (หรือได้จากไอเทม) โบนัสที่ระบุ `skill` เท่านั้นที่เปิดสกิลที่ยังไม่เรียนได้
- ขั้น upcast, awake และเงื่อนไข tree ดูจากเลเวลที่เรียนเอง
- สกิล active ที่ยังไม่เรียนแต่มีโบนัส ใส่ได้ที่ขั้น 0 จ่ายความจุเต็ม passive ที่ยังไม่เรียนไม่ได้อะไร
- ถอดแล้วสกิลใช้ไม่ได้หรือความจุเกิน `BuildValidator` บอกรหัสและรายชื่อสกิล ไม่ลบให้

### ชุด
`sets.json` ระบุ `pieces` และ `bonuses` (จำนวนชิ้น → ผล) โบนัสสะสม นับตาม `defId` ที่ไม่ซ้ำ อาวุธสองมือนับ 2

### ในไฟต์
- ผลของชิ้นมีที่มา `item:<id>` ผลของชุด `set:<id>` สกิลที่ไอเทมปล่อยคือ `item:<id>/<skill>`
- `castSkill`: สกิลโจมตีเกิดที่เป้าที่โดน สกิลช่วยเกิดที่ตัวผู้ใส่ ไม่เสียเวลาร่าย ไม่แตะ cooldown ไม่เพิ่ม gauge ไม่ยิงเหตุการณ์ `cast` สกิล `role:mobility` ใช้ไม่ได้
- ทุกครั้งที่ไอเทมปล่อยสกิล สกิลออกซ้ำจาก `copies` หรือชุดระเบิดไหม้ log มี `autoCast` บอกก่อนผล (`docs/engine/02-combat-rules.md` ข้อ 13)
- trigger ของไอเทมไม่ตอบสิ่งที่เกิดจาก proc เว้นแต่เขียน `allowProc: true` (เฉพาะประเภทที่มี `allowsProcTriggers`)
- `oncePerAction` เป็นค่าเริ่มต้น: สกิลหมู่โดนหลายตัวทอยครั้งเดียว

### อาวุธมือรอง (งาน 32)
- ใส่ไอเทมช่อง `weapon` แบบมือเดียวลง `offhand` ได้ เมื่อ passive ที่เรียนแล้วอนุญาตทั้งอาวุธมือหลักและชนิดของมือรอง
- ไอเทมชื่อเดียวกันใส่สองมือไม่ได้
- มือรองให้แถว ผลพิเศษ และนับชิ้นชุดตามปกติ ต้องผ่าน `requires` ของตัวเอง แต่**ค่าประจำตัวไม่บวกให้ตัวละคร** ใช้เฉพาะดาบที่ตีจากมือรอง

### บัฟนานขึ้น (`buffDurationBp`)
modifier แบบมีเวลาที่ผู้ใส่ให้ฝ่ายเดียวกัน (รวมตัวเอง) นานขึ้นตามค่านี้ รวมผลเสียที่สกิลให้ตัวเองด้วย ไม่รวมโล่และสถานะ

### อะไรนับเป็นตีปกติ

| การกระทำ | ติดผล "เมื่อตีปกติโดน" |
|---|---|
| ตีปกติ รวมเป้ารองและมือรอง | ติด |
| สกิลที่ใช้เอง เช่น Cleave | ไม่ติด |
| สกิลที่ไอเทมออกให้ | ไม่ติด |

การ์ดเขียน "เมื่อตีปกติโดน" เมื่อตัวกรองคือ `source:basic` และเติม "ด้วยอาวุธนี้" เมื่อผลอยู่บนอาวุธ

## ชนิดของผล

ค่าประจำตัว (`base`) แถว (`rows[].effect`) ผลพิเศษ (`powers`) และโบนัสชุดใช้รูปแบบเดียวกัน
ตัวเลขเขียนเป็น `{"$bal": "ชื่อ"}` แถวไม่ต้องใส่ `value` เพราะมาจาก `min`/`max`/`step`

| `type` | ตัวอย่าง |
|---|---|
| `stat` | `{"type": "stat", "stat": "str", "value": {"$bal": "base.str"}}` |
| `flat` | `{"type": "flat", "stat": "pAtk", "value": {"$bal": "base.pAtk"}}` |
| `modifier` | `{"type": "modifier", "stat": "damageDealtBp", "filter": {"all": ["element:fire"]}, "value": {"$bal": "base.fire"}}` |
| `capacity` | `{"type": "capacity"}` |
| `skillLevel` | `{"type": "skillLevel", "skill": "backstab"}` หรือ `"tags": {"all": ["class:sorcerer"]}` |
| `grantSkill` | `{"type": "grantSkill", "skill": "crow-swarm"}` (นิยามใน `items/skills.json`) |
| `trigger` | ดูข้างล่าง |
| `skillPatch` | `{"type": "skillPatch", "skill": "fireball", "patch": {"copies": {"count": {"$bal": "copies"}, "damageScaleBp": {"$bal": "copyScale"}}}}` |
| `convert` | `{"type": "convert", "attack": "mAtk", "from": "vit"}` |
| `rule` | `{"type": "rule", "rule": "burnStacks", "params": {"stacks": {"$bal": "stacks"}}}` |

trigger:

```json
{
  "type": "trigger", "on": "hit", "filter": {"all": ["source:basic"]},
  "internalCooldownMs": {"$bal": "proc.cooldown"},
  "effects": [{"type": "castSkill", "skill": "burning-hands", "level": 3}]
}
```

| ช่อง | ความหมาย |
|---|---|
| `on` | เหตุการณ์จาก `data/definitions/shared/events.json` |
| `view` | `doer` หรือ `receiver` ไม่ใส่คือค่าของเหตุการณ์ |
| `filter` | tag ที่ต้องตรง (`docs/shared/08-tags.md`) |
| `chanceBp` | โอกาส 1–9999 ไม่ใส่คือแน่นอน ในแถว ค่าของแถวคือโอกาส |
| `every` | ทำงานทุกครั้งที่ N |
| `oncePerAction`, `allowProc` | ดูกติกาในไฟต์ |
| `effects` | effect เดิมของสกิล, `castSkill`, หรือ `next` (`damageScaleBp`, `copies`, `noCooldown`, `filter`) |

`while` (ไม่บังคับ): `selfHpBelowBp`, `adjacentEnemiesAtLeast`, `inDangerArea` ใช้ได้กับ `modifier`, `trigger` และ `flat` ที่เป็น `pAtk`, `mAtk`, `armor`, `magicResist` เท่านั้น

## วิธีเพิ่ม

### จากหน้าเว็บ (งาน 40)
เปิดเว็บด้วย `--gm --content <data/content/stages ของ repo>` แล้วไปหน้า GM แท็บ **ไอเทม**
- **สร้างใหม่** ได้เฉพาะชนิดทั่วไป แถวต้องครบตามชนิด (6 แถว) หรือกด**คัดลอกเป็นชิ้นใหม่**จากชิ้นที่มีอยู่
- **บันทึกร่าง** เก็บใน `data/drafts/items/` ยังไม่มีผลในเกม **ลองสู้** ใช้ชิ้นบนหน้าจอโดยไม่บันทึก
- **ใช้จริง** เขียน `items.json`, `items.csv` และ `ids.lock` พร้อมกัน หลังผ่านตัวโหลดของเกม แล้วเว็บอ่านข้อมูลใหม่เอง ประวัติอยู่ใน `data/history/items/`
- ไอเทมที่ใช้จริงแล้วลบไม่ได้ **ปลดระวาง**ได้เมื่อไม่มีเซตหรือ build อ้างถึง และย้อนการแก้ได้จากประวัติ
- ชุดและเอกลักษณ์แก้ได้เฉพาะตัวเลขกับข้อความ
- เสร็จแล้ว commit ไฟล์ใน `data/` เข้า Git ตามปกติ

### แก้แค่ข้อมูล

| อยากเพิ่ม | ทำ |
|---|---|
| ไอเทม | เพิ่มใน `items.json` (`id`, `name`, `description`, `kind`, `slot`, `base`, `rows`, `powers`, ถ้ามี `weapon`, `set`, `requires`) และแถว CSV |
| แถว | เพิ่มใน `rows` (`id`, `group`, `effect`, `min`, `max`, `step`) CSV ใช้ id `ไอเทม/แถว` |
| ชุด | เพิ่มใน `sets.json` แล้วใส่ `set` ให้ชิ้นในชุด (`kind: set`) |
| unique | ไอเทม `kind: unique` ผลพิเศษใน `powers` สกิลเฉพาะใส่ใน `items/skills.json` |
| ประเภท | เพิ่มใน `kinds.json` (`rows`, `roll`) |
| ช่อง | เพิ่มใน `slots.json` (`positions`) |
| ระดับ | เพิ่มใน `tiers.json` และโอกาสใน CSV (รวมทุกระดับต้องได้ 10000) |
| กลุ่มแถว | เพิ่มใน `groups.json` |
| ชนิดอาวุธ | เพิ่มใน `character/weapons.json` + CSV (`itemOnly: true` ถ้าได้จากไอเทมเท่านั้น) เป็นของ node character |

ตัวอย่างที่ใช้งานได้ครบทุกแบบอยู่ใน `tests/fixtures/items/`

### ผลที่ไม่เคยมี (เพิ่มโค้ด)

ก่อนอื่นลองประกอบจาก `trigger` + effect เดิม หรือ effect แบบ `custom` ที่มีอยู่
ถ้าไม่ได้ ทำเป็น `rule`:

1. ตั้งชื่อและพารามิเตอร์ใน `ItemRules.Known` (`src/IdleRpg.Contracts/Model/ItemEffects.cs`)
2. เขียน `IEffectHandler` ใน `src/IdleRpg.Core` แล้ว `RegisterCustom` ใน `Skills/EffectRegistry.cs`
3. ใส่คำอธิบายใน `ItemText.Rule` (`src/IdleRpg.Web/ItemText.cs`) ไม่ใส่จะโชว์ชื่อ rule

handler ของ rule ถูกเรียกครั้งเดียวตอนเริ่มไฟต์กับผู้ใส่ ตัวอย่างที่ลงทะเบียนจากภายนอกคือ `DoubleDamageRule` ใน `tests/IdleRpg.Integration.Tests/ItemBattleTests.cs`

ชนิดของผลใหม่ทั้งชนิด (ไม่ใช่ rule) ต้องแก้ `ItemEffects.cs`, `ItemParser.cs`, `EquipmentRules.cs` หรือ engine และ `ItemText.cs`

### ภาพตอนสู้ (งาน 39)

- ไอเทมที่ปล่อยสกิลที่มีอยู่ได้ภาพเองจาก `autoCast` ไม่ต้องแก้หน้าเว็บ สกิลที่ยังไม่มีสคริปต์ใช้แบบทั่วไป
- ภาพเฉพาะของไอเทมหรือชุดอยู่ใน `client/public/skill-scripts.json` (`skills` ของสกิลเฉพาะ หรือ `items` ตามชื่อใน log เช่น `set:ash`)
- ดูทีละชิ้นที่ `/play/?view=effects&item=<id>` หรือปุ่ม "ดูเอฟเฟกต์" ในหน้าไอเทม ไฟต์มาจาก `/api/item-demo/<id>`

**ห้ามมี `if` ที่เช็ก id ของไอเทมในโค้ด** มี test สแกน `src/`
