# เพิ่มของใหม่เข้าเกม

ตัวเลขทุกตัวอยู่ใน `data/balance/*.csv` นิยามอ้างด้วย `{"$bal": "..."}` ห้ามใส่ตัวเลขสมดุลใน `definitions/` และไม่มีค่าสำรอง ขาดแถวไหนเกมไม่เปิดและบอกชื่อไฟล์กับช่อง

หลังเพิ่มทุกครั้ง

```
dotnet run -c Release --project src/IdleRpg.Sim -- ids
dotnet test -c Release
```

`ids` จด id ใหม่ลง `data/ids.lock` id ที่จดแล้วเปลี่ยนหรือใช้ซ้ำไม่ได้ จะเลิกใช้ให้ใส่ใน `definitions/shared/retired-ids.json` ส่วนชื่อที่แสดง (`name`) เปลี่ยนได้ ผลค้นหารอบเก่าเก็บชื่อของรอบนั้นไว้เอง

## อาชีพ

ตัวอย่างที่ test ใช้จริงอยู่ที่ `tests/fixtures/sixth-class/`

| ไฟล์ | ใส่อะไร | บังคับ |
|---|---|---|
| `definitions/character/progression.json` | ชื่อใน `progression.classes` ลำดับตรงนี้คือลำดับของเกมและใช้ตัดสินเมื่อเสมอ ต่อท้ายเสมอ | ใช่ |
| `definitions/character/class-base-stats.json` | `$id`, `base`, `perLevel`, `basicAttackAtk` (`P`, `M`, `max`), `defaultBehavior` | ใช่ |
| `balance/character/class-stats.csv` | แถว `<ชื่อ>,<ค่า>,base,perLevel,unit` | ใช่ |
| `definitions/character/skills/<ชื่อ>.json` กับ `balance/character/<ชื่อ>.csv` | สกิลของอาชีพ อย่างน้อยต้องมีสกิลที่ปลดที่เลเวล 1 | ใช่ |
| `definitions/looks/looks.json` `classes` | `name` และ `chart` (ลำดับสีกราฟ) ไม่ใส่ก็ได้ ได้ชื่อตาม id และสีถัดไปที่ว่าง | ไม่ |
| `definitions/character/class-tiers.json` | gauge และ passive ตามขั้น ไม่ใส่ = อาชีพไม่มี gauge | ไม่ |
| `progression.secretClasses` | ใส่ชื่อถ้าให้มี Magical Secrets | ไม่ |

สีกราฟมี 8 สี อาชีพที่ 9 ขึ้นไปจะเป็นสีเทาจนกว่าจะเพิ่มสีใน `wwwroot/style.css`

## สกิล

เพิ่มใน `definitions/character/skills/*.json` และแถวใน csv ชื่อเดียวกัน ช่องหลัก: `id`, `order` (ไม่ซ้ำ), `name`, `kind`, `classes` (อาชีพ เลเวลปลด เงื่อนไข), `maxLevel`, `capacity`, `targeting`, `effects`, `tags`, `awakes`

ภาพเอฟเฟกต์ใน `client/public/skill-scripts.json` (ไม่มีก็สู้ได้ แสดงแบบสำรอง)

**ต้องเขียนโค้ดเมื่อ** ใช้ effect หรือ `custom` handler ที่ยังไม่มี (`src/IdleRpg.Core`), trigger หรือ stat ใหม่ (และคำอธิบายใน `SkillText.cs`), หรือต้องการชิ้นส่วนภาพใหม่ (`client/src/replay/kit/pieces.ts`)

สกิลที่ใช้ท่าทางกายภาพหรือทำดาเมจจาก P.atk **ต้องใส่ `weaponAttack`** (มี test บังคับ): `any` ตีด้วยอาวุธ ได้คุณสมบัติของอาวุธที่ถือ, id ของอาวุธ (เช่น `hammer`) ได้เฉพาะอาวุธนั้น, `none` ไม่ได้

## กลไกใหม่ (effect ที่ข้อมูลยังบอกไม่ได้)

สกิลอ้างกลไกที่เขียนเป็นโค้ดด้วย effect แบบ `custom` พร้อมชื่อ rule และพารามิเตอร์

1. **engine** เขียน handler ใน `src/IdleRpg.Core/Skills/BuiltInEffects.cs` (ใช้ได้เฉพาะเลขจำนวนเต็มและตัวสุ่มของไฟต์) พร้อม test
2. พารามิเตอร์ทุกตัวอ้างตัวเลขจาก csv ด้วย `$bal`
3. **ui** เพิ่มคำอธิบายใน `SkillText.cs` และอภิธานศัพท์ `definitions/glossary/glossary.json` ถ้าเป็นคำที่ผู้เล่นต้องรู้
4. ถ้า effect ใช้ event ใหม่ ต้องเพิ่มใน contracts ก่อน (PR แยก) แล้วให้หน้า Replay อ่านได้

## สถานะใหม่

| ที่ | ใส่อะไร |
|---|---|
| `src/IdleRpg.Contracts/Model/Enums.cs` `StatusId` | ชื่อใหม่ **ต่อท้ายเสมอ** (PR แยกของ contracts) |
| `src/IdleRpg.Core/Battle/Battle.Status.cs` (และจุดที่สถานะมีผล เช่น `BattleEngine.cs`) | ผลของสถานะ ตัวเลขมาจาก `data/balance/` |
| `data/definitions/shared/tags.json` แกน `status` | id, ชื่อ, คำอธิบาย |
| `data/definitions/glossary/glossary.json` | คำอธิบายให้ผู้เล่น อ้าง `status:<ชื่อ>` |
| `src/IdleRpg.Web/SkillText.cs`, `wwwroot/app.js` | ชื่อไทย |
| `client/public/words.json` | ชื่อไทยและไอคอนบนกระดาน 3D |
| `client/src/scene/stage.ts` `CONTROLS` | เฉพาะสถานะที่คุมตัว |

## ศัตรูและกลุ่มศัตรู

- ศัตรู: `definitions/stages/enemies.json` กับ `balance/stages/enemies.csv` ช่อง `id`, `name`, `tags`, `about`, ค่าพลัง, `attackRange`, `behavior`, `skills`
- กลุ่มและด่าน: `definitions/stages/stage-config.json`, `balance/stages/stages.csv`, `data/content/stages/` (แก้ผ่านหน้า GM ได้)
- หน้าตา: `looks.json` `enemies.<id>` (`shape`, `mark`, `fill`, `stroke`, `model`) และ `groups.<id>.hint` ไม่ใส่ได้หน้าตาสำรอง
- **ต้องเขียนโค้ดเมื่อ** ต้องการ behavior ใหม่ หรือรูปทรง 2D ใหม่ (`wwwroot/enemies.js`) โมเดล 3D ใหม่ต้องเพิ่มไฟล์ใน `client/public/`

## คู่หู

`definitions/character/companions.json` `types` กับ `balance/character/companions.csv` ช่อง `id`, `name`, `behavior`, ค่าพลังเป็น bp ของเจ้าของ, `attackRange`, `skills` หน้าตาใน `looks.json` `companions.<id>` การค้นหา build ลองคู่หูใหม่ให้เอง

พลังโจมตีตั้งได้สองแบบ ใส่อย่างใดอย่างหนึ่ง
- `atkBp`: สัดส่วนของเจ้าของ ค่าเดียวทุกเลเวล
- `atkByLevel`: รายการจุด `{ "level", "bp" }` ที่โตตามเลเวลตัวละคร ไล่เป็นเส้นตรงระหว่างจุด ก่อนจุดแรกและหลังจุดสุดท้ายใช้ค่าของจุดนั้น เลเวลต้องเรียงจากน้อยไปมาก ไม่ซ้ำ และไม่เกินเลเวลตัน ตัวเลขทั้งเลเวลและ bp อยู่ใน `companions.csv` (ดูตัวอย่างที่ Striker)

## อาวุธ

`definitions/character/weapons.json` กับ `balance/character/weapons.csv` ช่อง `id`, `name`, `group`, `twoHanded`, `attackRange`, `basicAttackAtk`, `behavior`, `pAtkStat`, `crowdedPenaltyBp` หน้าตาใน `looks.json` `weapons.<id>`

`trait` (ไม่ใส่ก็ได้) คือคุณสมบัติที่ใช้กับสกิลที่ตีด้วยอาวุธ: `{ "kind": "sweep" | "pierce" | "armorBreak" | "followUp" | "backStrike", "bp": { "$bal": "traitBp" } }` อธิบายคำในอภิธานศัพท์ด้วย **ต้องเขียนโค้ดเมื่อ** ต้องการคุณสมบัติชนิดใหม่ (`WeaponTraitKind`, `Battle.Weapons.cs`, `SkillText.WeaponEffect`)

passive ถืออาวุธในมือรองเขียนใน `offHand` ของสกิล คู่ที่เปิดเพิ่มเมื่อสกิลและคลาสถึงเลเวลอยู่ใน `offHand.mastery` (`skillLevel`, `classLevel`, `main`, `weapons`, `capacity`) ใส่อาวุธสองมือใน `weapons` ได้ถ้าจะให้ถือคู่ ไม่ต้องแก้โค้ด

## ไอเทมและชุด

`definitions/items/items.json`, `sets.json`, `skills.json` กับ `balance/items/items.csv` สร้างจากแท็บไอเทมในหน้า GM ได้ **ต้องเขียนโค้ดเมื่อ** ต้องการ effect หรือ trigger ที่ยังไม่มี

## สิ่งที่ยังผูกกับชื่อ

- การศึกษาสมดุลเก่าของคำสั่ง `balance` ทดลองกับอาชีพเดิม 5 อาชีพ (`StudyClasses.cs`) อาชีพใหม่ไม่ทำให้พัง แต่ไม่ถูกศึกษาในส่วนนั้น
- tag ของอาชีพใช้ id เป็นชื่อแสดง
