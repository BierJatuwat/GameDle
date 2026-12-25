# Idle RPG (ชื่อชั่วคราว)

เกม idle RPG: ผู้เล่นปั้นตัวละครตัวเดียวแบบผสมคลาสได้อิสระ วางแผน build กับเงื่อนไขไว้ก่อน แล้วปล่อยให้สู้เองบนสนามหกเหลี่ยมแบบ TFT ผู้เล่น **ไม่ควบคุมอะไรระหว่างสู้**

## อ่านก่อนทำงาน
- `docs/01-overview.md` ภาพรวมและศัพท์
- `docs/02-combat-rules.md` กติกาต่อสู้ สูตร ลำดับการทำงาน
- `docs/03-progression.md` เลเวล แต้ม tree awake ขั้นอาชีพ
- `docs/04-classes.md` รายละเอียดอาชีพและสกิล
- `docs/05-data-schema.md` รูปแบบไฟล์ข้อมูล
- `docs/06-enemies-stages.md` ศัตรูและด่าน
- `docs/07-decisions.md` อะไรเคาะแล้ว อะไรเป็นค่าชั่วคราว

อ่านเฉพาะไฟล์ที่ prompt ของงานนั้นระบุ ถ้าไฟล์ขัดกัน: 02 และ 03 ชนะ 04 ส่วน `07-decisions.md` ชนะทุกไฟล์

## กฎที่ห้ามแหก
1. **Core ไม่รู้จักโลกภายนอก** `IdleRpg.Core` ห้ามอ้างถึงไฟล์ เครือข่าย UI เวลาจริง (`DateTime`, `Stopwatch`), engine หรือ NuGet ใดๆ
2. **ผลซ้ำได้เสมอ** input + seed เดิมต้องได้ event log เหมือนเดิมทุกไบต์ ห้ามใช้ `System.Random`, `Guid.NewGuid`, `float`, `double`, thread, หรือวนลูปบน `Dictionary`/`HashSet` ที่ลำดับมีผลต่อเกม ถ้าต้องเรียง ให้เรียงด้วย unit id
3. **ตัวเลขสมดุลอยู่ใน `data/`** ห้ามฝังตัวเลขสกิล ศัตรู หรือค่าด่านในโค้ด
4. **เลขจำนวนเต็มเท่านั้นใน Core** เปอร์เซ็นต์เก็บเป็น basis point (bp): 10000 = 100% เวลาเก็บเป็นมิลลิวินาที
5. **ห้ามเดาเงียบๆ** ถ้ากติกาไม่ชัด ให้เลือกแบบที่ง่ายที่สุด จดลงหัวข้อ "ข้อสมมติระหว่างพัฒนา" ใน `docs/07-decisions.md` แล้วบอกในสรุปท้ายงาน ถ้าการเลือกผิดจะต้องรื้อหลายไฟล์ ให้หยุดถามก่อน
6. **ทำเฉพาะงานใน prompt ปัจจุบัน** อย่าทำงานถัดไปล่วงหน้า อย่าเพิ่ม feature ที่ไม่ได้ขอ

## เทคโนโลยี
- .NET 10 SDK, C#, xUnit
- `src/IdleRpg.Core` target `netstandard2.1` (เผื่อย้ายไป Unity หรือ Godot) เปิด `Nullable`
- `src/IdleRpg.Data` โหลดและตรวจ JSON ด้วย `System.Text.Json`, target `netstandard2.1`
- `src/IdleRpg.Sim` console จำลองไฟต์จำนวนมาก, `net10.0`
- `src/IdleRpg.Web` ASP.NET Core minimal API + หน้าเว็บ replay สำหรับทดสอบเท่านั้น, `net10.0`
- `tests/IdleRpg.Tests` `net10.0`
- ทิศทางการอ้างอิง: Web, Sim → Data → Core ห้ามย้อน

## คำสั่ง
```
dotnet build
dotnet test
dotnet run --project src/IdleRpg.Sim -- --help
dotnet run --project src/IdleRpg.Web
```

## ถือว่างานเสร็จเมื่อ
- `dotnet build` ไม่มี warning และ `dotnet test` ผ่านทั้งหมด รวม test เก่า
- ทุกเกณฑ์ใน prompt มี test หรือผลรันยืนยัน
- commit แล้ว 1 งานต่อ 1 branch ชื่อ `task/NN-ชื่อสั้น` ข้อความ commit ภาษาอังกฤษ
- สรุปท้ายงาน: ทำอะไร, ข้อสมมติใหม่, สิ่งที่ยังไม่ได้ทำ

ห้ามแก้ test หรือข้อมูลใน `data/` เพื่อให้ผ่าน ถ้าเชื่อว่า test หรือข้อมูลผิด ให้หยุดแล้วอธิบาย

## สิทธิ์ของเนื้อหา
ชื่อสกิลบางส่วนอ้างจาก D&D SRD 5.2.1 (CC-BY-4.0) ห้ามใช้ชื่อหรือโลโก้ "D&D" / "Dungeons & Dragons" ในชื่อเกม UI หรือชื่อ project ให้เก็บข้อความเครดิตไว้ใน `NOTICE.md`
