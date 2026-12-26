# รูปแบบข้อมูล

## ไฟล์
| ไฟล์ | บทบาท |
|---|---|
| `skills-source.json` | ตารางสกิลทั้ง 119 แถวแบบข้อความ ใช้เป็น**ต้นฉบับ**ตอนแปลงสกิล ไม่ถูกโหลดในเกม |
| `skills.json` | สกิลที่แปลงแล้ว เกมโหลดไฟล์นี้ ตอนเริ่มมี 12 ตัว (Fighter, Sorcerer class level 1) |
| `combat-config.json` | ค่ากลางของการต่อสู้ |
| `class-base-stats.json` | ค่าพื้นฐานชั่วคราวของคลาส |
| `enemies.json`, `stage-config.json` | ศัตรูและด่าน |
| `stage-config.json` (preset) | `startCol`, `startRow` (ไม่ใส่ก็ได้): ช่องเกิดตายตัวของศัตรูตัวแรก |
| `class-tiers.json` | กลไกอาชีพ (gauge) และค่าตามขั้น I–V: `tierClassLevels`, `gauges[]` มี `id, class, countsOn (pAtkHit/spellCast), fullAt[5], uses[]` (`id, minTier, isBase, effect, valueBp[5]`) |

ใน `skills-source.json`: `requires`, `cooldownMs`, `mpCost`, `unlockLevel`, `maxLevel` เป็นค่าที่ใช้ได้เลย ส่วน `areaText`, `effectTextLv1`, `perLevelText` ต้องแปลงเป็น effect สกิลร่วมมีแถวละคลาส เมื่อแปลงแล้วให้เหลือ 1 รายการใน `skills.json` ที่มี `classes` หลายตัว

## สกิล
```json
{
  "id": "burning-hands",
  "name": "Burning Hands",
  "kind": "active",
  "classes": [{ "class": "Sorcerer", "unlockLevel": 1, "requires": [] }],
  "maxLevel": 20,
  "category": "aoeDamage",
  "noteType": "attack",
  "tags": ["spell", "fire"],
  "cooldownMs": 4000,
  "mpCost": 6,
  "castTimeMs": 0,
  "isBig": false,
  "targeting": { "range": 1, "shape": { "type": "cone", "depth": 2 }, "affects": "enemies" },
  "effects": [{ "type": "damage", "atk": "M", "base": 10500, "perLevel": 3500, "hits": 1 }]
}
```
- `noteType`: `attack | heal | control | buff` ต้องมีทุกสกิล active ทุกคลาส
- `tags`: `spell` หรือ `physical` อย่างใดอย่างหนึ่ง และธาตุถ้ามี (`fire, cold, lightning, radiant, necrotic, thunder, force, psychic, poison`)
- `affects`: `enemies | allies | self | summons`
- ทุกค่าที่โตตามเลเวล = `base + perLevel × (level − 1)`
- ค่าที่เพิ่มเป็นช่วงใช้ `stepEvery` และ `stepValue`: `base + stepValue × floor(level / stepEvery)`

`targeting.requiresTag` (ไม่ใส่ก็ได้): ใช้ได้เฉพาะเป้าที่มี tag นี้ เช่น `"humanoid"` ของ `hold-person`

## Effect ที่ engine ต้องรองรับ
| type | ช่องข้อมูลหลัก |
|---|---|
| `damage` | `atk, base, perLevel, hits, hitsPerLevel, neverMiss, bonusVs, retarget` |
| `heal` | `atk` หรือ `ofMaxHp`, `base, perLevel` |
| `shield` | `atk` หรือ `ofMaxHp`, `base, perLevel, durationMs` |
| `overTime` | `kind (damage/heal), statusId, atk, totalBase, totalPerLevel, durationMs` |
| `status` | `statusId, durationMs, valueBp, chanceBase, chancePerLevel` |
| `modifier` | `stat, base, perLevel, durationMs, target` |
| `displace` | `mode (push/pull/jumpBehind/jumpToFarthest), distance` |
| `area` | พื้นที่ค้าง: `durationMs, intervalMs, effects[]` |
| `summon` | `unitId, count, durationMs, statsFrom` |
| `trigger` | `on (hit/miss/kill/evade/shieldBreak/...), effects[], durationMs, internalCooldownMs` |
| `custom` | `handler, params` ใช้เมื่อประกอบจากข้างบนไม่ได้จริงๆ และต้องอธิบายเหตุผลใน PR |

passive ใช้ `modifier` แบบ `durationMs: null` หรือ `trigger`

เพิ่ม effect type ใหม่ได้ถ้ามีอย่างน้อย 2 สกิลใช้ ไม่เช่นนั้นใช้ `custom`

## การตรวจตอนโหลด
ต้องล้มพร้อมข้อความที่บอก id และ field เมื่อ: id ซ้ำ, `requires` อ้างสกิลที่ไม่มีในคลาสเดียวกัน, tree มีวงวน, เวลาไม่หาร 100 ลงตัว, active ไม่มี `noteType`/`category`, หรือมี field ที่ไม่รู้จัก
