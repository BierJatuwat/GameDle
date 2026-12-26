# งาน 00: ตั้งโครง project

คุณกำลังพัฒนาเกม idle RPG ที่ผู้เล่นวางแผนไว้ก่อนแล้วปล่อยให้ตัวละครสู้เอง อ่าน `CLAUDE.md` ก่อน แล้วอ่านส่วนที่งานนี้ใช้:
- CLAUDE.md
- docs/shared/01-overview.md
- docs/shared/07-decisions.md

## เป้าหมาย
มี solution ที่ build และ test ผ่านบนเครื่องเปล่า พร้อมโครงสร้างตามที่ `CLAUDE.md` กำหนด

## ก่อนเริ่ม
- ยืนยันว่ามี .NET 10 SDK ด้วย `dotnet --version` ถ้าไม่มีให้บอกวิธีติดตั้งแล้วหยุด
- สร้าง branch `task/00-bootstrap`
- สรุปแผนสั้นๆ ว่าจะสร้างหรือแก้ไฟล์ใด แล้วลงมือได้เลย หยุดถามเฉพาะเมื่อกติกาขัดกันหรือการเดาผิดจะต้องรื้อหลายไฟล์

## สิ่งที่ต้องทำ
1. `git init` ถ้ายังไม่มี repo แล้ว commit ไฟล์ตั้งต้นทั้งหมดก่อนแก้อะไร
2. สร้าง `.gitignore`, `.editorconfig`, `Directory.Build.props` (Nullable เปิด, warning เป็น error) และ `global.json` ล็อก SDK .NET 10
3. สร้าง project ทั้ง 5 ตัวและการอ้างอิงตามทิศทางที่กำหนด
4. `IdleRpg.Core` เป็น `netstandard2.1`: ตั้ง `LangVersion` ที่ใช้ record และ `init` ได้ และใส่ `IsExternalInit` เองในโค้ด ไม่ใช้ NuGet
5. ตั้งให้ไฟล์ใน `data/` ถูกคัดลอกไป output ของ Sim, Web และ Tests
6. เพิ่ม GitHub Actions ที่ build และ test

## ห้ามทำ
- ห้ามเขียนกติกาเกม

## เกณฑ์ว่าเสร็จ
- [ ] test ที่ตรวจว่า assembly `IdleRpg.Core` ไม่อ้างอิง assembly อื่นนอกจาก netstandard
- [ ] test ที่สแกนซอร์ส Core แล้วล้มเมื่อพบคำว่า `System.Random`, `DateTime`, `Stopwatch`, `Guid.NewGuid`, `float `, `double `
- [ ] `dotnet build` ไม่มี warning และ test ทั้งหมดผ่าน รวม test เก่า

## ปิดงาน
- จดข้อสมมติใหม่ลง `docs/shared/07-decisions.md`
- commit แล้วสรุป: ทำอะไร ผลของแต่ละเกณฑ์ ข้อสมมติ และสิ่งที่ค้าง
