# Idle RPG (ชื่อชั่วคราว)

เกม idle RPG: ผู้เล่นปั้นตัวละครตัวเดียวแบบผสมคลาสได้อิสระ วางแผน build กับเงื่อนไขไว้ก่อน แล้วปล่อยให้สู้เองบนสนามหกเหลี่ยมแบบ TFT ผู้เล่น **ไม่ควบคุมอะไรระหว่างสู้**

## แผนที่ node
แต่ละ node มี `CLAUDE.md` ของตัวเอง **อ่านของ node ที่จะแก้ก่อนเริ่มเสมอ**

| node | โค้ด | ข้อมูล | เอกสาร |
|---|---|---|---|
| contracts | `src/IdleRpg.Contracts`, `src/IdleRpg.Data` | – | `docs/shared/` |
| engine | `src/IdleRpg.Core` | `data/definitions/engine/`, `data/balance/engine/` | `docs/engine/` |
| character | `src/IdleRpg.Character` | `data/definitions/character/`, `data/balance/character/` | `docs/character/` |
| item | `src/IdleRpg.Items` | `data/definitions/items/`, `data/balance/items/` | `docs/items/` |
| stage | `src/IdleRpg.Stages` | `data/definitions/stages/`, `data/balance/stages/`, `data/content/stages/` | `docs/stages/` |
| balance | `src/IdleRpg.Sim` | `data/balance/` | `docs/balance/` |
| ui | `src/IdleRpg.Web`, `client/` | – | – |

ทิศทางการอ้างอิง (มี test บังคับ): engine, character, item, stage และ Data อ้างได้แค่ contracts ส่วน Sim และ Web ประกอบทุกอย่างเข้าด้วยกัน

## ขอของข้าม node
- ห้ามแก้โค้ดของ node อื่นเอง ให้เปิด issue "ขอของข้าม node" บอกว่าต้องการอะไร เพื่ออะไร และ type ใน contracts ที่เสนอ
- ของที่สอง node ใช้ร่วมกันต้องอยู่ใน contracts และแก้เป็น PR แยก ดู `CONTRIBUTING.md`

## กฎที่ห้ามแหก
1. **โค้ดกติกาไม่รู้จักโลกภายนอก** (Contracts, Core, Character, Items, Stages) ห้ามอ้างถึงไฟล์ เครือข่าย UI เวลาจริง (`DateTime`, `Stopwatch`), engine เกม หรือ NuGet ใดๆ
2. **ผลซ้ำได้เสมอ** input + seed เดิมต้องได้ event log เหมือนเดิมทุกไบต์ ห้ามใช้ `System.Random`, `Guid.NewGuid`, `float`, `double`, thread, หรือวนลูปบน `Dictionary`/`HashSet` ที่ลำดับมีผลต่อเกม ถ้าต้องเรียง ให้เรียงด้วย unit id
3. **ตัวเลขสมดุลอยู่ใน `data/balance/`** ห้ามฝังในโค้ดหรือในนิยาม และห้ามมีค่าสำรอง (ข้อยกเว้น: ตัวเลขใน `data/content/` เช่น จำนวนมอนและเลเวลของด่าน เป็นเนื้อหาที่ GM เขียน ไม่ใช่ตัวเลขสมดุล)
4. **เลขจำนวนเต็มเท่านั้นในโค้ดกติกา** เปอร์เซ็นต์เก็บเป็น basis point (bp): 10000 = 100% เวลาเก็บเป็นมิลลิวินาที
5. **ห้ามเดาเงียบๆ** ถ้ากติกาไม่ชัด ให้เลือกแบบที่ง่ายที่สุด จดลงหัวข้อ "ข้อสมมติระหว่างพัฒนา" ใน `docs/shared/07-decisions.md` แล้วบอกในสรุปท้ายงาน ถ้าการเลือกผิดจะต้องรื้อหลายไฟล์ ให้หยุดถามก่อน
6. **ทำเฉพาะงานใน prompt ปัจจุบัน** อย่าทำงานถัดไปล่วงหน้า อย่าเพิ่ม feature ที่ไม่ได้ขอ

## เอกสาร
อ่านเฉพาะไฟล์ที่งานนั้นต้องใช้ ถ้าไฟล์ขัดกัน: `engine/02` และ `character/03` ชนะ `character/04` ส่วน `shared/07-decisions.md` ชนะทุกไฟล์

## เทคโนโลยีและคำสั่ง
.NET 10 SDK, C#, xUnit โปรเจกต์กติกาและ Data target `netstandard2.1` เปิด `Nullable`

```
dotnet build -c Release
dotnet test -c Release                               # ปกติ ไม่รันชุดศึกษาสมดุล
dotnet test -c Release --filter Category=Balance     # ชุดศึกษาสมดุล เมื่อเจ้าของเกมสั่งตรวจ balance
dotnet run -c Release --project src/IdleRpg.Sim -- --help
dotnet run --project src/IdleRpg.Web
```

## ถือว่างานเสร็จเมื่อ
- `dotnet build` ไม่มี warning และ `dotnet test` ผ่านทั้งหมด รวม test เก่า
- ทุกเกณฑ์ใน prompt มี test หรือผลรันยืนยัน
- commit แล้ว ข้อความภาษาอังกฤษ branch ชื่อ `<node>/<เรื่อง>` (งานตาม prompt ใช้ `task/NN-ชื่อสั้น`)
- สรุปท้ายงาน: ทำอะไร, ข้อสมมติใหม่, สิ่งที่ยังไม่ได้ทำ

หลัง push ไม่ต้องนั่งรอ CI ถ้า `dotnet test -c Release` ในเครื่องผ่านแล้ว ให้ทำงานต่อได้ และแจ้งเจ้าของเกมเฉพาะเมื่อ CI ไม่ผ่าน

ห้ามแก้ test หรือข้อมูลใน `data/` เพื่อให้ผ่าน ถ้าเชื่อว่า test หรือข้อมูลผิด ให้หยุดแล้วอธิบาย

## สิทธิ์ของเนื้อหา
ชื่อสกิลบางส่วนอ้างจาก D&D SRD 5.2.1 (CC-BY-4.0) ห้ามใช้ชื่อหรือโลโก้ "D&D" / "Dungeons & Dragons" ในชื่อเกม UI หรือชื่อ project ให้เก็บข้อความเครดิตไว้ใน `NOTICE.md`
