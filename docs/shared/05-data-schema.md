# รูปแบบข้อมูล

## ไฟล์

`data/definitions/` บอกว่าของแต่ละอย่าง**ทำอะไร** ส่วน `data/balance/` เก็บ**ตัวเลข**ที่ปรับสมดุลได้

| นิยาม (`data/definitions/`) | ตัวเลข (`data/balance/`) | node |
|---|---|---|
| `character/skills/{fighter,rogue,sorcerer,cleric,bard,shared}.json` | `character/{คลาส,shared}.csv` | character |
| `character/class-base-stats.json` | `character/class-stats.csv` | character |
| `character/stats.json` | `character/stats.csv` | character |
| `character/capacity.json` | `character/capacity.csv` | character |
| `character/class-tiers.json` | `character/class-tiers.csv` | character |
| `character/companions.json` | `character/companions.csv` | character |
| `character/progression.json` | (เป็นโครงของเกมทั้งไฟล์) | character |
| `character/builds/*.json` | (build ตัวอย่าง ไม่มีตัวเลขสมดุล) | character |
| `engine/combat.json` | `engine/combat.csv` | engine |
| `stages/enemies.json`, `stages/stage-config.json` | `stages/enemies.csv`, `stages/stages.csv` | stage |

### ตัวเลขสมดุล

```
id,param,base,perLevel,unit
burning-hands,cooldown,4000,,ms
burning-hands,damage,10500,3500,bp
```

- นิยามอ้างตัวเลขด้วยชื่อ: `{ "$bal": "damage" }` คือคอลัมน์ `base`, `{ "$perLevel": "damage" }` คือคอลัมน์ `perLevel`
- `id` คือ `id` ของ object ที่ใกล้ที่สุดรอบจุดที่อ้าง ไฟล์ที่ไม่มี `id` ประกาศด้วย `"$id"`
- หน่วยที่รู้จัก: `bp`, `ms`, `flat`
- ตัวโหลดรายงานทุกข้อพร้อมกัน: อ้างค่าที่ไม่มี, แถวที่ไม่มีใครใช้, id+param ซ้ำ, หน่วยไม่รู้จัก, ไฟล์ CSV ที่ไม่มีใครอ่าน
- **อยู่ในนิยาม ไม่ใช่ CSV:** `unlockLevel`, `maxLevel`, เลเวลในเงื่อนไข tree, `tier`, `minTier`, `range`, ขนาดรูปทรง (`radius`, `length`, `width`, `depth`), `attackRange` และค่าโครงของเกม (ขนาดสนาม, tick, เวลาไฟต์สูงสุด, จำนวนช่อง, เพดานคลาสเลเวล)
- `order` ในนิยามสกิลคือลำดับของสกิลในรายการรวม ใช้กับการสุ่ม build และการแสดงผล สกิลใหม่ใช้เลขที่ว่าง

ตัวอย่างด้านล่างเขียนตัวเลขตรงๆ เพื่อให้อ่านง่าย ในไฟล์จริงตัวเลขสมดุลเป็นการอ้างถึง CSV

ตารางต้นฉบับเดิม `docs/archive/skills-source.json` เลิกใช้แล้ว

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
| `displace` | `mode (push/pull/jumpBehind/jumpToFarthest/emergeBehind), distance` (`emergeBehind` มี `minDistance` ด้วย) |
| `area` | พื้นที่ค้าง: `durationMs, intervalMs, effects[]` |
| `summon` | `unitId, count, durationMs, statsFrom` |
| `trigger` | `on (hit/miss/kill/evade/shieldBreak/...), effects[], durationMs, internalCooldownMs` |
| `custom` | `handler, params` ใช้เมื่อประกอบจากข้างบนไม่ได้จริงๆ และต้องอธิบายเหตุผลใน PR |

passive ใช้ `modifier` แบบ `durationMs: null` หรือ `trigger`

เพิ่ม effect type ใหม่ได้ถ้ามีอย่างน้อย 2 สกิลใช้ ไม่เช่นนั้นใช้ `custom`

## การตรวจตอนโหลด
ต้องล้มพร้อมข้อความที่บอก id และ field เมื่อ: id ซ้ำ, `requires` อ้างสกิลที่ไม่มีในคลาสเดียวกัน, tree มีวงวน, เวลาไม่หาร 100 ลงตัว, active ไม่มี `noteType`/`category`, หรือมี field ที่ไม่รู้จัก

## Awake
สกิล active มี `awakes` ได้ เรียง `tier` 1, 2, 3 ขั้นหนึ่งเป็น patch เดียว หรือ `{ "tier": 2, "choices": [patch, patch] }` patch มีช่อง (ใส่เฉพาะที่ใช้):
`effects` (ต่อท้าย effect ต่อเป้า), `selfEffects` (เกิดกับผู้ใช้ครั้งเดียวต่อการร่าย), `traits[]` (`name, value, radius`), `targeting`, `category`, `hits`, `damageScaleBp`, `healScaleBp`, `shieldScaleBp`, `statusDurationMs`

ชื่อ trait อยู่ใน `Model/AwakeDef.cs` ชื่อที่ไม่รู้จักโหลดไม่ผ่าน `overTime` แบบ `heal` ใช้ `ofMaxHp` แทน `atk` ได้

## ค่าการเติบโต
`definitions/character/progression.json` → `progression`: `maxClassLevel, jobLevelsPerClassLevel, activeCapPerClassLevel, awakeLevels[3], subclassTiers[]`

## ข้อมูล build
รูปแบบตาม 03 ข้อ 9 อ่านและเขียนด้วย `BuildJson` เพิ่ม `name`, `element` ได้ และใช้ `skills: [{ "skill", "level" }]` แทน `spentPoints` ได้สำหรับ build ทดสอบ

## ขั้นอาชีพ (`class-tiers.json`)
- `gauges[]`: `id, class, countsOn, fullAt[5], maxCharges[5]?, uses[]`
  - `countsOn`: `pAtkHit, spellCast, sneakAttack, healAndDamage` (`fullAt` เป็น bp ของ HP สูงสุด), `note`
  - use: `id, minTier, isBase, effect, valueBp[5], value2Bp[5]?, params{}?` use ที่ไม่ใช่ `isBase` ต้องเลือกสายย่อย `id` เดียวกันก่อน
- `passives[]`: `id, class, minTier, valueBp[]?, params{}?` ทำงานเองเมื่อถึงขั้น
- เงื่อนไขเพลงของ Bard อยู่ใน `conditions` ของ build ใช้ key `songHeal`, `songCharm`

## ฟิลด์ที่เพิ่มในงาน 12
- สกิล active: `cooldownStepEvery` + `cooldownStepMs` = cooldown ลด `cooldownStepMs` ทุกๆ `cooldownStepEvery` เลเวล
- สกิล: `traits[{name,value}]` กติกาเสริมที่ใช้ร่วมกับ awake ที่เพิ่มคือ `doubleBelowHp` (value = bp ของ HP เป้า) และ `resetAndDashOnKill`
- stat ใหม่ของ modifier: `skillSpeedBp` (cooldown เดินเร็วขึ้น), `reflectBp`, `undyingBp` (HP ไม่ต่ำกว่า 1), `freeAttackBp`, `momentumFullAt` (จำนวนครั้งที่ Momentum ต้องการ)
- trigger `on` เพิ่ม `meleeEvade` (ศัตรูประชิดตีตัวเองพลาด)
- custom handler ใน passive: `intercept` {radius, cooldownMs} และ `lowHpRegen` {base, perLevel, hpBelowBp} ใช้ custom เพราะแต่ละอย่างมีสกิลเดียว

## ฟิลด์ที่เพิ่มในงาน 13
- effect `nextHit` {base, perLevel, crit}: การตีโดยตรงครั้งถัดไปของผู้ใช้แรงขึ้น (และคริแน่นอนถ้า `crit`)
- effect `status`: `valuePerLevelBp` เพิ่ม `valueBp` ต่อเลเวล สำหรับพิษ ค่านี้คือดาเมจพิษที่เพิ่ม
- awake: `overTimeScaleBp` คูณดาเมจต่อเนื่อง
- stat ใหม่: `healTakenBp`, `sneakBonusBp`, `firstHitTakenBp`, `areaTakenBp`, `hitFloorBp`, `sureStrikeBp`, `cloneBp`
- custom: `randomHits` {base, perLevel, hits}, `rupture` {base, perLevel}, `plague` {radius, base, perLevel}
- trait: `cooldownCutOnSneak`, `armorPierceBp`, `strikeNextOnKill`, `overTimeCanCrit`, `poisonMaxStacks`, `poisonPersists`, `poisonAroundSelf` {value = ชั้น, radius}, `startHidden`, `critBeforeMs`, `stealthOnKillMs`, `targetsFarthest`

## ฟิลด์ที่เพิ่มในงาน 14

- trait `raiseOnKillMs`: เป้าที่ถูกสกิลฆ่าลุกมาสู้ฝั่งผู้ร่ายตามเวลา
- trait `centers`: สกิลวงที่วางหลายจุด แต่ละเป้าโดนครั้งเดียว
- trait `driftsForward`: พื้นที่เลื่อน 1 ช่องไปทางฝั่งตรงข้ามหลังทุกครั้งที่ทำดาเมจ
- trait `strikesOnEntry`: พื้นที่ทำดาเมจเมื่อมีคนอยู่หรือเดินเข้า ไม่เกินครั้งละ `intervalMs` ต่อคน
- stat `metamagicAllBp`: ระหว่างมีผล ทุกเวทใช้วิธีใช้ของ gauge ได้โดยไม่เสียค่า gauge
- custom `timeStop` params `durationMs`, `bossDurationMs`

## ฟิลด์ที่เพิ่มในงาน 15

- `summon` ฟิลด์เสริม: `totalBase`, `totalPerLevel`, `intervalMs`, `range`, `hpShareBp` (0 = ไม่กินช่อง โดนตีไม่ได้), `oncePerEnemy`, `moves`
- trigger `attacked`: ผู้ถือถูกโจมตีโดยตรง ผลไปที่ผู้โจมตี
- awake `modifierScaleBp`
- traits: `guideHits`, `guideRadiantBp`, `lifestealBp`, `hpForDamageBp` (`costBp`, `floorBp`), `cleanseTarget`, `overhealScaleBp`, `smiteAfterHealBp`, `castAtStart`, `followsCaster`
- stats: `deathWardBp`, `overhealCapBp`
- custom: `guide` (bp, hits), `cutMaxHp` (bp), `revivify` (hpBp, perLevelBp), `massHeal`, `resetCooldowns`
## ฟิลด์ที่เพิ่มในงาน 16

- `progression`: `secretSlotLevels`, `secretUnlockGap`, `secretCap`
- build: `magicalSecrets` (รายชื่อ skill id)
- summon `statsFrom: casterMax` ใช้ atk ที่สูงกว่าของผู้ร่าย
- traits: `pullInstead`, `freeCastOnCharge`, `freeCastOnEvade`, `glowNote`, `shieldToHeal`
- stats: `inspireBonusBp`, `crossAtkBp`, `encoreBp`, `allSongsBp`, `echoBp`, `critTakenBp`
- custom: `shieldPerHit` (bp, durationMs), `grandFinale` (base, perLevel, perCharge), `randomStatus`, `powerStun` (durationMs, thresholdBp, perLevelBp, chanceBp), `wordKill` (thresholdBp, bossBp, bossPerLevelBp)
## ฟิลด์ที่เพิ่มในงาน 17
- `data/definitions/character/companions.json`: `returnMs`, `maxSkills`, `types[]` แต่ละสายมี `id`, `name`, `behavior`, `hpBp`, `atkBp`, `armorBp`, `magicResistBp`, `attackRange`, `skills[]` (`id`, `name`, `category` ไม่ใส่ก็ได้, `cooldownMs`, `targeting`, `effects`)
- `targeting.affects` เพิ่ม `owner` (เจ้าของของคู่หู) และ `behavior` เพิ่ม `stayByOwner`
- custom handler ใหม่: `guardOwner`, `takeHit` (`shareBp`, `durationMs`), `cutCooldowns` (`ms`), `cleanseStatus` (`count`)
- build: `"companion": { "type": "guardian", "skills": ["roar", "take-hit"], "startCell": { "col": 3, "row": 2 } }` โดย `startCell` ไม่ใส่ก็ได้
## ฟิลด์ที่เพิ่มในงาน 18
- `POST /api/battle` รับ `custom` (build JSON ตาม `BuildJson`) แทน `build` ได้
- `GET /api/editor/data` รายการคลาส สกิล คู่หู และค่าจำกัด
- `POST /api/editor/check` ส่ง build JSON ได้ข้อผิดพลาดทั้งหมด แต้ม เพดาน ตัวเลือกที่เปิดอยู่ คำอธิบายสกิล และ build JSON รูปแบบมาตรฐาน

## character level และ stat

`stats.json`: `pointsPerLevel`, `maxCharacterLevel`, `statCap`, `bracketSize`, `bracketCosts[]` (ราคาต่อจุดของแต่ละช่วง) และผลต่อ 1 จุดของ `str, agi, vit, int, dex, luk` ค่า `Bp` เป็น basis point ค่า `Centi` เป็นหนึ่งในร้อย

build (ไม่ใส่ก็ได้): `characterLevel` (ค่าปริยาย 1) และ `stats` เช่น `{ "str": 20, "agi": 0 }` ตัวที่ไม่ระบุเป็น 0

`combat.json` เพิ่ม `evasionCapBp`: เพดานหลบรวมทุกแหล่งของเป้า ก่อนหักด้วยโอกาสโดน

## ความจุสกิล
- ทุกสกิลมี `capacity` และ `capacityPerRank` (passive ก็มี ค่าเป็น 0) ตัวเลขอยู่ใน CSV ของคลาสนั้น
- passive ที่ลดความจุของสกิลนอก tree ของตัวเองมี `capacityDiscount` (`base, perLevel` หน่วย bp)
- `character/capacity.json`: ความจุรวม, เพดานส่วนลด, ส่วนลดจาก STR/INT และ class level ที่เริ่มได้ส่วนลด
- build: `ranks` = id สกิลในช่อง → ขั้น upcast ที่ใส่ ไม่ระบุคือขั้นสูงสุดที่ปลดล็อก

## สกิล mobility (งาน 24)
สกิลที่ `category` เป็น `mobility` ต้องมีบล็อก `mobility` และสกิลหมวดอื่นห้ามมี
```json
"mobility": { "purpose": "escape", "mode": "safeCell", "style": "blink", "carry": 1 }
```
- `purpose`: `escape` / `engage` / `rescue` เป็นเงื่อนไขปริยาย เกณฑ์อยู่ใน `skillConditions` ของ config กติกา
- `mode`: `safeCell` / `dashLine` / `leapToCluster` / `pullAlly`
- `style`: `dash` / `leap` / `roll` / `blink` / `pull` ใช้แสดงผลอย่างเดียว
- ระยะเคลื่อนที่คือ `targeting.range` · `carry` คือจำนวนเพื่อนติดตัวที่พาไปด้วย (ไม่ใส่ = 0)
- เงื่อนไขใหม่ใน build: `adjacentEnemiesAtLeast` (ตัวเลข), `inDangerArea` (true)

## ท่าตามอาวุธ (งาน 27)
อาวุธมี `group` (ธนูคือ `ranged`) อาวุธเดิมของทุกคลาสอยู่กลุ่ม `melee` เพิ่มกลุ่มใหม่ได้ด้วยข้อมูลอย่างเดียว

สกิลมีท่าหลัก และ `forms` สำหรับกลุ่มอาวุธอื่น:
```json
"forms": [ { "group": "ranged", "name": "Fan Shot",
  "targeting": { "range": 3, "shape": { "type": "cone", "depth": 3 }, "affects": "enemies" } } ]
```
- ท่าเปลี่ยนได้: `name`, `targeting`, `damageScaleBp`, `effects` (เพิ่มจากของสกิล displace มาก่อน), `dropDisplace`, `mobility`
- ที่ไม่ใส่ใช้ของสกิล · เลเวล, ความจุ, cooldown, tree, synergy, upcast ไม่เปลี่ยน
- awake ที่เปลี่ยนการเล็งต้องมี `forms: [{ group, targeting }]` ให้ทุกท่าที่เล็งต่างจากท่าหลัก (ตัวตรวจข้อมูลบังคับ)
- mobility `mode` เพิ่ม `shootThenRetreat`, `retreatThenShoot` และ `retreat` (ถอยได้ไกลสุดกี่ช่อง)
- awake ขั้นที่มีตัวเลือกใส่ `defaultsToFirst: true` ได้ build ที่ไม่ระบุจะได้ตัวเลือกแรก
- trait มี `count` (เช่น `cooldownCutOnHits`: โดนกี่ตัวจึงลด)
- trait ของงาน 28: `nextSpellOnShieldBreakBp` (`durationMs`), `cooldownLeftOnDodgeBp`, `cooldownCutOnHits`
- สถานะ `root`: เดินและใช้ท่าเคลื่อนที่ไม่ได้ แต่ยังตีและร่ายได้

## อาวุธ
`definitions/character/weapons.json` + `balance/character/weapons.csv`: `id`, `name`, `group`, `twoHanded`, `attackRange`, `basicAttackAtk`, `behavior` (นิสัยปริยาย), `pAtkStat` (stat ที่ให้ P.atk แทน STR), `crowdedPenaltyBp` (ตีตรงแบบ `P` แรงลงเมื่อมีศัตรูติดตัว), `tag` (tag หมวด `weapon` ของชนิดนี้ ไม่ใส่คือ `group`), `pattern` (`single` ปริยาย, `adjacent` = โดนศัตรูที่ติดทั้งเป้าและผู้ตีด้วย, `line` = โดนตัวข้างหลังเป้าในแนวตรงจนสุดระยะ), `secondaryDamageBp` (แรงของเป้ารอง), `armorPierceBp` (ตีปกติทะลุเกราะ)

- build มี `weapon` (ไม่ใส่หรือว่าง = อาวุธเดิมของคลาส)
- สกิลทุกตัวใส่กับอาวุธไหนก็ได้ สกิล active มี `usesWeaponRange` (ระยะตามอาวุธเมื่อไกลกว่าระยะของสกิล)
