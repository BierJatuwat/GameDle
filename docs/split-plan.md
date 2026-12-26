# งาน 21: แผนย้ายไฟล์ (รออนุมัติ ยังไม่ได้ย้ายอะไร)

สำรวจจาก `main` ที่ `3006309` (test ผ่าน 713/713, ไม่มี branch ค้าง)
namespace คงเป็น `IdleRpg.Core` เหมือนเดิม ไม่เปลี่ยนชื่อ type

## โค้ด

| ไฟล์เดิม | node ใหม่ | โปรเจกต์ |
|---|---|---|
| `IdleRpg.Core/Model/*` (14 ไฟล์) | contracts | `IdleRpg.Contracts` |
| `Core/Battle/BattleEvent.cs`, `BattleInput.cs` | contracts | |
| `Core/Skills/SkillConditions.cs` | contracts | |
| `Core/Grid/HexCell.cs` | contracts | |
| `Core/Numerics/Bp.cs`, `Pcg32.cs` | contracts (engine และ stage ใช้ร่วม) | |
| `Core/Units/CharacterBuild.cs` | contracts (Data, Sim, Web อ่าน) | |
| `EquippedGauge` ใน `Core/Gauges/GaugeRegistry.cs` | contracts (แยกเป็นไฟล์ใหม่) | |
| `Core/Battle/` ที่เหลือ (Battle*.cs, BattleEngine, BattleUnit, DamageFormula, EventLogSerializer, Targeting) | engine | `IdleRpg.Core` |
| `Core/Gauges/*`, `Core/Skills/*` ที่เหลือ | engine | |
| `Core/Grid/AreaAim.cs`, `Board.cs`, `HexShapes.cs` | engine | |
| `Core/Units/Awakening, BuildValidator, Progression, StatCalculator, UnitFactory` | character | `IdleRpg.Character` |
| `Core/Stages/StageFactory, StageRunner` | stage | `IdleRpg.Stages` |
| (ใหม่ ว่าง) | item | `IdleRpg.Items` |
| `IdleRpg.Data/*` | contracts | คงโปรเจกต์เดิม อ้างแค่ Contracts |
| `IdleRpg.Sim/*` | balance | คงเดิม |
| `IdleRpg.Web/*` | ui | คงเดิม |
| `Core/IsExternalInit.cs` | ใช้ร่วมแบบ link ทุกโปรเจกต์ netstandard2.1 | |

## จุดที่โค้ดอ้างข้าม node และวิธีตัด

| จุด | ปัญหา | วิธีแก้ |
|---|---|---|
| `BattleInput.Effects`, `GaugeUses` | contracts อ้าง registry ของ engine | contracts มี interface ว่าง `IEffectRegistry`, `IGaugeRegistry` ให้ engine implement |
| `StageRunner` เรียก `BattleEngine.Run` | stage อ้าง engine | รับฟังก์ชันรันไฟต์ `Func<BattleInput, BattleResult>` ทาง constructor |
| `Data/Parsing/Validator.cs` เรียก `GaugeRegistry` | Data อ้าง engine | รายชื่อผลของ gauge อยู่ใน contracts และมี test ฝั่ง engine ยืนยันว่าตรงกับ registry |

## ข้อมูล

| ไฟล์เดิม | นิยาม | ตัวเลขสมดุล |
|---|---|---|
| `data/skills.json` | `definitions/character/skills/{fighter,rogue,sorcerer,cleric,bard,shared}.json` | `balance/character/{คลาส,shared}.csv` |
| `class-base-stats.json` | `definitions/character/` | `balance/character/class-stats.csv` |
| `class-tiers.json` | `definitions/character/` | `balance/character/class-tiers.csv` |
| `companions.json` | `definitions/character/` | `balance/character/companions.csv` |
| `companion-builds.json`, `test-builds.json` | `definitions/character/builds/` | ไม่มี |
| `enemies.json`, `stage-config.json` | `definitions/stages/` | `balance/stages/{enemies,stages}.csv` |
| `combat-config.json` | โครง (tick, ขนาดสนาม, เวลาสูงสุด) → `definitions/engine/`; เพดานคลาสเลเวลและช่องสกิล → `definitions/character/` | `balance/engine/combat.csv` |
| `skills-source.json` | `docs/archive/` (เลิกใช้) | |

## Test

| โปรเจกต์ | ไฟล์ |
|---|---|
| `Contracts.Tests` | HexCell, Numerics, GameData, GameDataValidation, SkillSource, ทิศทางการอ้างอิง (ใหม่) |
| `Engine.Tests` | BattleEngine, BattleSetup, Board, HexShapes, DamageFormula, SkillEngine, Status, CorePurity (ขยายให้ครอบทุกโปรเจกต์กลาง) |
| `Stages.Tests` | Stage |
| `Balance.Tests` | Simulator, Balance |
| `Ui.Tests` | Web, BuildEditor |
| `Integration.Tests` (ใหม่) | test สกิลและขั้นอาชีพทุกคลาส, Awake, ClassFix, Companion, GaugeChoice, Progression, StarterKit, TierSetup |

Test สกิลคลาสสร้างยูนิตผ่าน character แล้วสู้ใน engine จึงอยู่โปรเจกต์ integration กฎห้ามอ้างข้ามใช้กับ `src/` เท่านั้น
`Character.Tests` จะเกิดจากการแยกเฉพาะกรณีที่ตรวจ build ล้วนๆ ออกจาก Progression ถ้าไม่ต้องแก้เนื้อหา test

## เอกสาร

`docs/01, 05, 07` → `docs/shared/`, `02` → `docs/engine/`, `03, 04` → `docs/character/`, `06` → `docs/stages/`, `docs/balance/` คงที่

## ข้อเสนอที่ต้องเคาะพร้อมตาราง

1. **เส้นแบ่งนิยามกับตัวเลข** `skills.json` มีเลขจำนวนเต็ม 1,368 ตัว
   - ไป CSV: ดาเมจ ฮีล โล่ (base, perLevel), cooldown, MP, เวลาร่าย, ระยะเวลาผล, โอกาส, ค่าบัฟดีบัฟ, จำนวนครั้งโจมตี
   - อยู่ในนิยาม: unlockLevel, maxLevel, เงื่อนไข tree, tier, range และขนาดรูปทรง (radius, width, length)
2. **ข้อมูลของ test กลไก** (31 จาก 36 ไฟล์อ่าน `data/` หรือ config จริง) ใช้สำเนาข้อมูล ณ วันแยกเก็บเป็น fixture ใน `tests/` ตัวเลขที่ test ตรวจอยู่จึงไม่ต้องเขียนใหม่
3. **test เก่าที่ต้องแก้เพราะการย้าย** เปลี่ยน path ข้อมูล, `StageTests` ส่งฟังก์ชันรันไฟต์เพิ่ม, `SkillSourceTests` อ่านจาก `docs/archive/` ไม่ลบ test ใด

`gate` ตอนนี้ไม่ผ่าน 1 ข้อ (ยอมรับไว้ใน 19b) เกณฑ์ "เหมือนก่อนแยก" จึงรวมข้อที่ไม่ผ่านนั้นด้วย
