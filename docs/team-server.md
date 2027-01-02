# เปิดเว็บให้ทีมทดสอบใช้ (งาน 41)

ทีม → Cloudflare Access (รหัสทางอีเมล) → Cloudflare Tunnel → เว็บบนเครื่องของเจ้าของเกม
ไม่ต้องเปิดพอร์ตที่ router ไม่มีรหัสผ่านของเราเอง และยังไม่มีผู้เล่นจริงหรือฐานข้อมูล

ชื่อเมนูของ Cloudflare เปลี่ยนได้ ถ้าหาไม่เจอให้ดูชื่อที่ใกล้เคียง

## สิ่งที่ต้องมี
- Docker Desktop (ตั้งให้เปิดเองตอน login: Settings → General) และ Git
- บัญชี Cloudflare กับโดเมนที่ใช้ name server ของ Cloudflare (ตัวอย่างในที่นี้ `game.example.com`)

## 1. เตรียมโฟลเดอร์ทีม
แยกจากโฟลเดอร์ที่คุณเขียนโค้ด งานของทีมอยู่ที่นี่

```powershell
git clone https://github.com/BierJatuwat/GameDle.git C:\GameDle-team\repo
```
```powershell
git -C C:\GameDle-team\repo switch -c team-content
```
```powershell
New-Item -ItemType Directory -Force C:\GameDle-team\records, C:\GameDle-team\balance, C:\GameDle-team\backups, C:\GameDle-team\config
```
```powershell
Copy-Item C:\GameDle-team\repo\src\IdleRpg.Web\team.example.json C:\GameDle-team\config\team.json
```
```powershell
Copy-Item C:\GameDle-team\repo\deploy\team.env.example C:\GameDle-team\config\team.env
```

ไฟล์ใน `config\` มีอีเมล โดเมน และ token **ห้าม commit เข้า repo** (repo เป็น public)

## 2. ตั้ง Access ก่อน (ก่อนต่อ tunnel เสมอ)
ถ้าต่อ tunnel ก่อน จะมีช่วงที่คนนอกเข้าถึงหน้าเว็บได้ (เว็บยังปฏิเสธเพราะไม่มี token แต่ไม่ควรพึ่งด่านเดียว)

1. Cloudflare → **Zero Trust** จดชื่อทีม: `https://<ทีมของคุณ>.cloudflareaccess.com`
2. Settings → Authentication → เปิด **One-time PIN**
3. Access → Applications → Add → **Self-hosted** ใส่โดเมน `game.example.com`
4. Policy: **Allow**, Include → **Emails** ใส่อีเมลของสมาชิกทีละคน (อย่าใช้ Everyone)
5. จด **Application Audience (AUD) Tag** จากหน้า Overview ของ application

## 3. สร้าง tunnel
1. Zero Trust → Networks → Tunnels → Create → **Cloudflared** ตั้งชื่อ
2. คัดลอก **token** (ส่วนยาวหลัง `--token`) ไปใส่ `TUNNEL_TOKEN=` ใน `C:\GameDle-team\config\team.env`
3. Public hostname: `game.example.com` → Service **HTTP** `web:5229` (พอร์ต 5229 เท่านั้น ห้ามใช้ 5228)
4. ถ้ามีตัวเลือก **Protect with Access** ในหน้า hostname ให้เปิด

## 4. ตั้งค่าเว็บ
`config\team.json`:

| ช่อง | ใส่ |
|---|---|
| `domain` | `game.example.com` |
| `accessTeam` | `https://<ทีมของคุณ>.cloudflareaccess.com` |
| `audience` | AUD Tag จากข้อ 2 |
| `tunnelAddress`, `ownerAddress` | **`0.0.0.0` ทั้งคู่** (ใน container เท่านั้น ภายนอกถูกจำกัดด้วย compose) |
| `contact` | คนที่สมาชิกติดต่อเมื่อเข้าไม่ได้ |
| `members` | `email`, `name` (ชื่อเล่น ห้ามเป็นอีเมล เพราะลงในประวัติที่ commit), `role` |

role: `tester` ดู จัด build สู้ สร้างและลองร่าง · `gm` + บันทึกด่าน/แคมเปญ ใช้จริงไอเทม ปรับสถานะคอมเมนต์ · `owner` + ปลดระวาง ลบ และย้อนกลับ

ตั้งค่าไม่ครบ เว็บจะไม่เปิดและบอกว่าขาดอะไร (`docker compose ... logs web`)

## 5. เปิดครั้งแรก
```powershell
docker build -f C:\GameDle-team\repo\deploy\Dockerfile --build-arg "CODE_VERSION=$(git -C C:\GameDle-team\repo rev-parse --short=12 HEAD)" -t hexbound-web:current C:\GameDle-team\repo
```
```powershell
docker compose --env-file C:\GameDle-team\config\team.env -f C:\GameDle-team\repo\deploy\compose.yml up -d
```

`compose` ตั้ง `restart: unless-stopped` เมื่อเครื่องรีสตาร์ทและ Docker Desktop เปิด เว็บกลับมาเอง
คุณเองเข้าได้ที่ `http://localhost:5228` บนเครื่องนี้โดยไม่ต้อง login

## 6. ตรวจว่าปิดจริง (ทำทุกข้อ)
- หน้าต่างไม่ระบุตัวตน เปิด `https://game.example.com` → ต้องเจอหน้าล็อกอินของ Cloudflare
- ใช้อีเมลที่ไม่อยู่ในรายชื่อ → ต้องไม่ได้รหัส หรือเข้าไม่ได้
- จากมือถือที่ปิด Wi-Fi เปิด `http://<IP บ้าน>:5228` และ `:5229` → ต้องต่อไม่ได้
- จากอีกเครื่องในบ้าน เปิด `http://<IP เครื่องนี้ใน LAN>:5228` → ต้องต่อไม่ได้
- มุมล่างขวาของหน้าเว็บบอกเวอร์ชันโค้ดและข้อมูล ด้านบนบอกอีเมลและ role ของคุณ

## เพิ่มหรือเอาสมาชิกออก
แก้ **ทั้งสองที่**: Policy ใน Access และ `members` ใน `team.json` แล้ว

```powershell
docker compose --env-file C:\GameDle-team\config\team.env -f C:\GameDle-team\repo\deploy\compose.yml restart web
```

## อัปเดต
```powershell
powershell -ExecutionPolicy Bypass -File C:\GameDle-team\repo\deploy\update.ps1 -TeamHome C:\GameDle-team
```

ทำตามลำดับ: backup → commit งานทีมลง `team-content` → รวม `origin/main` และ build ในที่แยก → ตรวจว่าโหลดข้อมูลได้ → หยุดตัวเดิมและสลับ
ขั้นไหนล้ม ตัวเดิมยังทำงานต่อและสคริปต์บอกสาเหตุ สคริปต์**ไม่เลือกข้างเมื่อข้อมูลชน** และ**ไม่ push**

**ข้อมูลชน** (`CONFLICT` ตอนรวม): เปิด `C:\GameDle-team\repo` รวม `origin/main` เอง แก้ไฟล์ที่ชนโดยถามเจ้าของงาน commit แล้วรันสคริปต์ใหม่

**ส่งงานทีมเข้า main** ใช้สองคำสั่งที่สคริปต์พิมพ์ให้ (push `team-content` แล้วเปิด PR)

ตั้งแต่งาน 52 การ build image จะติดตั้ง `wasm-tools` ใน image และ compile ตัวช่วยรันบนเบราว์เซอร์ด้วย
ครั้งแรกจึงดาวน์โหลดเพิ่มหลายร้อย MB และช้าลงหลายนาที

## ย้อนรุ่นโค้ด
```powershell
docker tag hexbound-web:previous hexbound-web:current
```
```powershell
docker compose --env-file C:\GameDle-team\config\team.env -f C:\GameDle-team\repo\deploy\compose.yml up -d
```
ถ้ารุ่นเก่าอ่านข้อมูลใหม่ไม่ได้ ให้กู้ข้อมูลจาก backup ที่สคริปต์ทำไว้ก่อนอัปเดตด้วย

## backup และกู้คืน
service `backup` เก็บ `data/` และ `records/` ลง `C:\GameDle-team\backups` วันละครั้ง ลบของเก่าเกิน 14 วัน
ควรคัดลอกโฟลเดอร์นี้ไปที่อื่นเป็นระยะ (อยู่เครื่องเดียวกัน ดิสก์เสียคือหายพร้อมกัน)

```powershell
powershell -ExecutionPolicy Bypass -File C:\GameDle-team\repo\deploy\restore.ps1 -TeamHome C:\GameDle-team -Backup C:\GameDle-team\backups\<ชื่อไฟล์>.tar.gz
```
ของที่อยู่ก่อนกู้ถูกย้ายไป `before-restore-<เวลา>` ไม่ถูกลบ

## รันค้นหา build (งาน 45)
สั่งจากแท็บ "สั่งรัน" ของหน้าแดชบอร์ด `gm` สั่งแผนที่ประมาณไม่เกิน 2 ชั่วโมงได้ (ปกติคือ `small`) ที่นานกว่านั้น รวมถึง `normal` และ `night` ต้องเป็น `owner`

- ผลอยู่ใน `C:\GameDle-team\balance` เก็บ 30 รอบหรือ 2 GB แล้วลบรอบเก่าสุด ยกเว้นรอบที่ปักหมุด
  ปรับได้ด้วย `--balanceKeep=<จำนวนรอบ>` และ `--balanceMb=<MB>` ใน `command` ของ `compose.yml`
- ใช้คอร์ไม่เกิน "ทั้งหมด − 2" ลดลงได้ด้วย `--balanceThreads=<จำนวน>` Docker Desktop จำกัดคอร์และ RAM ของ container ในหน้า Settings → Resources
- อัปเดตหรือรีสตาร์ตกลางคัน งานขึ้นว่า "ถูกขัดจังหวะ" และกดทำต่อได้ ถ้าโค้ดเปลี่ยนไปแล้วต้องสั่งรอบใหม่
- ถ้าติดตั้งไว้ก่อนมีงานนี้ สร้างโฟลเดอร์ `C:\GameDle-team\balance` ก่อนอัปเดต

## ปิดฉุกเฉิน
```powershell
docker compose --env-file C:\GameDle-team\config\team.env -f C:\GameDle-team\repo\deploy\compose.yml stop tunnel
```
คนข้างนอกเข้าไม่ได้ทันที ส่วน `localhost:5228` ยังใช้ได้ ถ้าสงสัยว่า token รั่ว ให้ลบ tunnel ใน Cloudflare แล้วสร้างใหม่

## เมื่อมีคนออกจากทีม
1. เอาอีเมลออกจาก Policy ใน Access
2. Zero Trust → My Team → Users → เลือกคนนั้น → **Revoke** session
3. เอาออกจาก `team.json` แล้ว restart web
4. ถ้าเคยเข้าเครื่องหรือเห็น token ให้สร้าง tunnel token ใหม่

## ห้ามทำ
- เปิดพอร์ตที่ router หรือใช้ลิงก์ tunnel ชั่วคราว (`trycloudflare.com`) ที่ไม่มี Access
- ใช้รหัสผ่านรวมของทีม
- เปิดให้บุคคลทั่วไป ก่อนมีสิ่งที่เขียนใน [11-database-plan.md](shared/11-database-plan.md)

## ลองปรับไอเทม (งาน 46)
`tester` กด "เช็กสมดุล" ที่หน้าไอเทมได้ (ไม่เกิน 10 ครั้งต่อชั่วโมง) แบบเต็มที่แท็บ "ลองปรับไอเทม" ต้องเป็น `gm` (3 ครั้งต่อชั่วโมง)
ต้องมีผลค้นหา build ที่เสร็จแล้วอย่างน้อยหนึ่งรอบ ผลเก็บใน `balance\` ที่เดียวกัน เช็กด่วนแทรกคิวและพักงานยาวไว้ชั่วคราว

## แดชบอร์ด balance (งาน 45)

- เปิดที่ `/play/?view=balance` หรือเมนู "แดชบอร์ด" ของทุกหน้า
- tester ดูผลและเวลาโดยประมาณได้ gm สั่งรันแผนที่ประมาณไม่เกิน 2 ชั่วโมง owner สั่งได้ทุกแผน ปักหมุด และลบ
- เครื่อง server ต้องมีที่ว่างสำหรับ `balance/` (ค่าตั้งต้นเก็บ 30 รอบ ไม่เกิน 2 GB) และ RAM ว่างราว 1 GB ตอนรัน
- `small` ใช้ราว 22 นาทีบน 10 คอร์ เว็บใช้งานได้ตามปกติระหว่างรัน
- หลังอัปเดตโค้ดต้อง build image ใหม่ (`deploy/update.ps1`)

