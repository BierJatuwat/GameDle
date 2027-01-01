# แผนฐานข้อมูล PostgreSQL (ร่าง)

ตอนนี้**ยังไม่มีการต่อฐานข้อมูล** ไม่มี package ฐานข้อมูล ของจริงของข้อมูลเกมยังเป็น JSON/CSV ใน Git เอกสารนี้คือสิ่งที่ต้องทำในวันที่จะต่อ

## สิ่งที่เตรียมไว้แล้ว

| ของ | อยู่ที่ |
|---|---|
| อ่านข้อมูลเกมผ่าน `IContentSource` เท่านั้น บันทึกผ่าน `IContentStore` | `IdleRpg.Data` |
| id ถาวรกับการปลดระวาง | `data/ids.lock`, `data/definitions/shared/retired-ids.json` |
| เลขเวอร์ชันของ build และของข้อมูลเกม (`ContentVersion`) | `BuildFormat`, `ContentVersion` |
| ตัวแปลงข้อมูลเป็นตาราง และตัวอ่านจากตาราง | `TableConverter`, `TableContentSource` |

วันต่อจริงต้องเขียนแค่ตัวเชื่อม: ตัวอ่านที่ดึงแถวจาก PostgreSQL มาเป็น `ContentTables` แล้วส่งให้ `TableContentSource` และตัวเขียนของ CI กติกาเกมและหน้าเว็บไม่ต้องแก้

## ตารางข้อมูลเกม

ทุกตารางมี `content_version` ข้อมูลหนึ่งชุดอยู่ครบในเวอร์ชันของตัวเอง ไม่แก้แถวเดิม ตัวอ่านประกอบเอกสารกลับจาก `body` ส่วนคอลัมน์อื่นและตารางลูกมีไว้ค้นหา

`documents.shape`: `object` = เนื้อหาอยู่ใน `documents.body`, `entity` = อยู่ในแถวเดียวของตารางตัวเอง, `list` = เรียงแถวตาม `position`, `balance` = อยู่ใน `balance_numbers`

```sql
CREATE TABLE content_versions (
    content_version text PRIMARY KEY,
    git_commit text NOT NULL,
    created_at timestamptz NOT NULL DEFAULT now()
);

-- มีแถวเดียว: เวอร์ชันที่เกมใน environment นี้ใช้อยู่
CREATE TABLE active_content (
    only_row boolean PRIMARY KEY DEFAULT true CHECK (only_row),
    content_version text NOT NULL REFERENCES content_versions
);

CREATE TABLE documents (
    content_version text NOT NULL REFERENCES content_versions,
    document text NOT NULL,
    shape text NOT NULL,
    body jsonb,
    PRIMARY KEY (content_version, document)
);

CREATE TABLE balance_numbers (
    content_version text NOT NULL REFERENCES content_versions,
    document text NOT NULL,
    position integer NOT NULL,
    id text NOT NULL,
    param text NOT NULL,
    base integer,
    per_level integer,
    unit text NOT NULL,
    PRIMARY KEY (content_version, document, position),
    UNIQUE (content_version, document, id, param)
);

CREATE TABLE skills (
    content_version text NOT NULL REFERENCES content_versions,
    document text NOT NULL,
    position integer NOT NULL,
    id text,
    name text,
    kind text,
    category text,
    max_level integer,
    body jsonb NOT NULL,
    PRIMARY KEY (content_version, id)
);

CREATE TABLE skill_classes (
    content_version text NOT NULL REFERENCES content_versions,
    skill_id text NOT NULL,
    class text NOT NULL,
    unlock_level integer,
    PRIMARY KEY (content_version, skill_id, class)
);

CREATE TABLE skill_tags (
    content_version text NOT NULL REFERENCES content_versions,
    skill_id text NOT NULL,
    tag text NOT NULL,
    PRIMARY KEY (content_version, skill_id, tag)
);

CREATE TABLE items (
    content_version text NOT NULL REFERENCES content_versions,
    document text NOT NULL,
    position integer NOT NULL,
    id text,
    name text,
    kind text,
    slot text,
    weapon text,
    set_id text,
    body jsonb NOT NULL,
    PRIMARY KEY (content_version, id)
);

CREATE TABLE item_requirements (
    content_version text NOT NULL REFERENCES content_versions,
    item_id text NOT NULL,
    stat text NOT NULL,
    value integer,
    PRIMARY KEY (content_version, item_id, stat)
);

CREATE TABLE item_rows (
    content_version text NOT NULL REFERENCES content_versions,
    item_id text NOT NULL,
    row_id text NOT NULL,
    group_id text,
    PRIMARY KEY (content_version, item_id, row_id)
);

CREATE TABLE item_skills (
    content_version text NOT NULL REFERENCES content_versions,
    item_id text NOT NULL,
    skill_id text NOT NULL,
    PRIMARY KEY (content_version, item_id, skill_id)
);

CREATE TABLE item_tags (
    content_version text NOT NULL REFERENCES content_versions,
    item_id text NOT NULL,
    tag text NOT NULL,
    PRIMARY KEY (content_version, item_id, tag)
);

CREATE TABLE item_sets (
    content_version text NOT NULL REFERENCES content_versions,
    document text NOT NULL,
    position integer NOT NULL,
    id text,
    name text,
    body jsonb NOT NULL,
    PRIMARY KEY (content_version, id)
);

CREATE TABLE item_set_pieces (
    content_version text NOT NULL REFERENCES content_versions,
    set_id text NOT NULL,
    item_id text NOT NULL,
    PRIMARY KEY (content_version, set_id, item_id)
);

CREATE TABLE item_slots (
    content_version text NOT NULL REFERENCES content_versions,
    document text NOT NULL,
    position integer NOT NULL,
    id text,
    name text,
    positions integer,
    body jsonb NOT NULL,
    PRIMARY KEY (content_version, id)
);

CREATE TABLE item_kinds (
    content_version text NOT NULL REFERENCES content_versions,
    document text NOT NULL,
    position integer NOT NULL,
    id text,
    name text,
    body jsonb NOT NULL,
    PRIMARY KEY (content_version, id)
);

CREATE TABLE item_tiers (
    content_version text NOT NULL REFERENCES content_versions,
    document text NOT NULL,
    position integer NOT NULL,
    id text,
    row_count integer,
    chance_bp integer,
    body jsonb NOT NULL,
    PRIMARY KEY (content_version, document, position)
);

CREATE TABLE item_groups (
    content_version text NOT NULL REFERENCES content_versions,
    document text NOT NULL,
    position integer NOT NULL,
    id text,
    name text,
    weight integer,
    body jsonb NOT NULL,
    PRIMARY KEY (content_version, id)
);

CREATE TABLE weapons (
    content_version text NOT NULL REFERENCES content_versions,
    document text NOT NULL,
    position integer NOT NULL,
    id text,
    name text,
    group_id text,
    two_handed boolean,
    item_only boolean,
    body jsonb NOT NULL,
    PRIMARY KEY (content_version, id)
);

CREATE TABLE enemies (
    content_version text NOT NULL REFERENCES content_versions,
    document text NOT NULL,
    position integer NOT NULL,
    id text,
    name text,
    behavior text,
    body jsonb NOT NULL,
    PRIMARY KEY (content_version, id)
);

CREATE TABLE enemy_tags (
    content_version text NOT NULL REFERENCES content_versions,
    enemy_id text NOT NULL,
    tag text NOT NULL,
    PRIMARY KEY (content_version, enemy_id, tag)
);

CREATE TABLE events (
    content_version text NOT NULL REFERENCES content_versions,
    document text NOT NULL,
    position integer NOT NULL,
    id text,
    name text,
    view text,
    body jsonb NOT NULL,
    PRIMARY KEY (content_version, id)
);

CREATE TABLE tags (
    content_version text NOT NULL REFERENCES content_versions,
    id text NOT NULL,
    axis text,
    name text,
    PRIMARY KEY (content_version, id)
);

CREATE TABLE companions (
    content_version text NOT NULL REFERENCES content_versions,
    id text NOT NULL,
    name text,
    PRIMARY KEY (content_version, id)
);

CREATE TABLE retired_ids (
    content_version text NOT NULL REFERENCES content_versions,
    document text NOT NULL,
    position integer NOT NULL,
    id text,
    kind text NOT NULL,
    reason text,
    replacement text,
    body jsonb NOT NULL,
    PRIMARY KEY (content_version, kind, id)
);

CREATE TABLE builds (
    content_version text NOT NULL REFERENCES content_versions,
    document text NOT NULL,
    position integer NOT NULL,
    id text,
    body jsonb NOT NULL,
    PRIMARY KEY (content_version, document, position)
);

CREATE TABLE encounters (
    content_version text NOT NULL REFERENCES content_versions,
    document text NOT NULL,
    position integer NOT NULL,
    id text,
    name text,
    body jsonb NOT NULL,
    PRIMARY KEY (content_version, id)
);

CREATE TABLE campaigns (
    content_version text NOT NULL REFERENCES content_versions,
    document text NOT NULL,
    position integer NOT NULL,
    id text,
    name text,
    status text,
    author text,
    body jsonb NOT NULL,
    PRIMARY KEY (content_version, id)
);

CREATE INDEX items_by_slot ON items (content_version, slot);
CREATE INDEX items_by_kind ON items (content_version, kind);
CREATE INDEX items_by_set ON items (content_version, set_id);
CREATE INDEX skill_classes_by_class ON skill_classes (content_version, class);
CREATE INDEX skill_tags_by_tag ON skill_tags (content_version, tag);
CREATE INDEX item_skills_by_skill ON item_skills (content_version, skill_id);
CREATE INDEX item_tags_by_tag ON item_tags (content_version, tag);
CREATE INDEX item_requirements_by_stat ON item_requirements (content_version, stat, value);
CREATE INDEX campaigns_by_status ON campaigns (content_version, status);
```

`jsonb` ไม่เก็บลำดับ field ซึ่งไม่เป็นไร เพราะตัวแปลงเรียง field ให้แล้วและ test โหลดเกมจากรูปนั้น ลำดับใน array ยังอยู่ครบ
`data/ids.lock` ไม่ขึ้นฐานข้อมูล เป็นเครื่องมือตรวจใน Git

## ตารางข้อมูลผู้เล่น (ร่าง)

ของจริงอยู่ในฐานข้อมูล ห้ามเข้า Git ไม่เก็บรหัสผ่านเอง ให้ผู้ให้บริการยืนยันตัวตนทำ

```sql
CREATE TABLE players (
    player_id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    external_id text NOT NULL UNIQUE,
    display_name text NOT NULL,
    created_at timestamptz NOT NULL DEFAULT now()
);

CREATE TABLE characters (
    character_id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    player_id bigint NOT NULL REFERENCES players,
    name text NOT NULL,
    character_level integer NOT NULL
);

CREATE TABLE character_builds (
    build_id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    character_id bigint NOT NULL REFERENCES characters,
    format_version integer NOT NULL,
    saved_with_content_version text NOT NULL,
    build jsonb NOT NULL,
    revision integer NOT NULL DEFAULT 1,
    active boolean NOT NULL DEFAULT false
);

CREATE TABLE owned_items (
    item_uid text PRIMARY KEY,
    player_id bigint NOT NULL REFERENCES players,
    item_id text NOT NULL,
    tier integer NOT NULL,
    format_version integer NOT NULL,
    instance jsonb NOT NULL
);

CREATE TABLE progress (
    character_id bigint NOT NULL REFERENCES characters,
    track text NOT NULL,            -- 'route' หรือ 'campaign:<id>'
    stage integer NOT NULL,
    state jsonb NOT NULL,
    PRIMARY KEY (character_id, track)
);
```

- `owned_items.item_id` และ id ใน `build` อ้าง id ถาวร จึงไม่มี foreign key ข้ามไปตารางข้อมูลเกม ตอนโหลดให้ใช้ `retired_ids` แปลง id ที่ปลดระวาง
- อ่าน build: ส่งผ่าน `BuildFormat.ToCurrent` เสมอ เวอร์ชันใหม่กว่าเกมต้องปฏิเสธและไม่เขียนทับ
- บันทึก build: `UPDATE ... WHERE build_id = ? AND revision = ?` ถ้าไม่มีแถวถูกแก้ แปลว่ามีที่อื่นแก้ไปก่อน

## เส้นทางของทีม

1. แก้ข้อมูลเกมใน branch แล้วเปิด PR
2. CI: build, `dotnet test` (รวม id lock, ตัวแปลงตาราง, round trip)
3. merge เข้า `main`
4. CI ดันข้อมูลทั้งชุดเข้าฐานกลางเป็น `content_version` ใหม่ ใน transaction เดียว ถ้าเวอร์ชันนั้นมีแล้วไม่ต้องทำอะไร
5. สลับ `active_content` ใน dev แล้วจึง staging และ production เมื่อยืนยัน
6. ย้อนกลับ: สลับ `active_content` ไปเวอร์ชันก่อน ไม่ต้องลบอะไร

แยกฐาน dev / staging / production คนละฐาน คนละรหัส

## ใครเป็นเจ้าของข้อมูลชนิดไหน (งาน 40)

ข้อมูลหนึ่งชนิดมีเจ้าของเดียว เมื่อมีฐานข้อมูลแล้ว:

| ข้อมูล | ของจริงอยู่ที่ | แก้ทาง |
|---|---|---|
| สกิล คลาส กติกา tag ช่องใส่ ชนิดไอเทม อาวุธ ตัวเลขของสิ่งเหล่านี้ | Git | PR |
| ไอเทม (รวมเซต) ด่าน กลุ่มมอน แคมเปญ | ฐานข้อมูล | หน้า GM |
| ผู้เล่นและของที่ถือ | ฐานข้อมูล | ตัวเกม |

- **deploy** สร้าง `content_version` ใหม่ = ส่วนของ Git จาก commit ใหม่ + ส่วนของฐานข้อมูลจากเวอร์ชันที่ใช้อยู่ แล้วตรวจรวมกันด้วยตัวโหลดของเกม ถ้าไอเทมอ้างสกิลที่หายไป deploy ล้มและบอกชื่อ ไม่สลับเวอร์ชัน
- **ใช้จริง** จากหน้า GM สร้างเวอร์ชันใหม่ใน transaction เดียวแล้วสลับ `active_content`
- deploy กับการกดใช้จริงต้องไม่ทับกัน: ทั้งคู่ล็อกแถว `active_content` (`SELECT ... FOR UPDATE`) ก่อนอ่านเวอร์ชันฐาน
- เกมหลาย server ต้องรู้เมื่อเวอร์ชันเปลี่ยน (`LISTEN/NOTIFY` หรือถามเป็นระยะ) ไฟต์หนึ่งใช้ข้อมูลเวอร์ชันเดียวตั้งแต่ต้นจนจบ
- ของใหม่สร้างและลองใน staging ก่อน แล้ว**เลื่อนขึ้น** production ทีละชิ้น การสร้างใน production ตรงๆ ทำได้เฉพาะคนที่ได้รับสิทธิ์
- ส่งออกไอเทมจากฐานข้อมูลเป็นไฟล์แบบใน Git ได้เสมอ (`TableContentSource` อ่านเอกสารกลับมาครบ) เพื่อ test และสำรอง

หน้าสร้างไอเทมเขียนผ่าน `IItemStore` เท่านั้น ตอนนี้ตัวจริงคือ `TextItemStore` (ไฟล์) วันต่อฐานจริงเขียนตัวใหม่ของ interface นี้ หน้าเว็บ API และตัวตรวจไม่ต้องแก้ และต้องผ่าน test ชุดเดียวกับไฟล์ (`ItemWorkshopTests`)

### ตารางของหน้าสร้างไอเทม (ร่าง)

```sql
CREATE TABLE item_drafts (
    item_id text PRIMARY KEY,
    body jsonb NOT NULL,            -- นิยามกับตัวเลข
    revision integer NOT NULL DEFAULT 1,
    saved_by text NOT NULL,
    saved_at timestamptz NOT NULL DEFAULT now()
);

CREATE TABLE item_history (
    entry_id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    item_id text NOT NULL,
    action text NOT NULL,           -- publish, edit, retire, revert
    note text NOT NULL DEFAULT '',
    before jsonb,
    after jsonb,
    done_by text NOT NULL,
    done_at timestamptz NOT NULL DEFAULT now()
);

CREATE TABLE team_members (
    email text PRIMARY KEY,
    display_name text NOT NULL,
    can_draft boolean NOT NULL DEFAULT true,
    can_publish boolean NOT NULL DEFAULT false
);
```

### ก่อนเปิดหน้า GM ออกอินเทอร์เน็ตจริง

ต้องมีครบ: ทีม login, server ตรวจสิทธิ์ทุกคำขอ, บัญชีทีมแยกจากบัญชีผู้เล่น, จำกัดความถี่คำขอ, backup ที่ลองกู้คืนแล้ว ระหว่างพัฒนาทีมเข้าหน้า GM ผ่าน Cloudflare Access

## ทีมทดสอบก่อนมีฐานข้อมูล (งาน 41)

ทีมประมาณ 10 คนใช้เว็บบนเครื่องของเจ้าของเกมผ่าน Cloudflare Access และ Tunnel ([team-server.md](../team-server.md)) ข้อมูลเกมที่ทีมแก้อยู่ใน working copy แยกและเข้า Git ทาง branch `team-content` กับ PR ประวัติการแก้พร้อมอีเมล ลิงก์แชร์ และปัญหาที่แจ้ง อยู่ในโฟลเดอร์ `records` บนเครื่อง **ไม่เข้า Git**
เมื่อต่อฐานข้อมูล `records` กลายเป็นตารางของทีม และรายชื่อสมาชิกใน `team.json` กลายเป็น `team_members`

## ข้อตกลง

- ข้อมูลที่ Git เป็นเจ้าของแก้ผ่าน PR เท่านั้น ห้ามแก้ในฐานกลางตรงๆ
- ข้อมูลผู้เล่นมีฐานข้อมูลเป็นของจริง ห้ามเข้า Git
- **รหัสเชื่อมต่อห้ามอยู่ใน repo** เก็บใน secret ของ CI และ environment variable ของเครื่องที่รัน
- ก่อนมีฐานข้อมูล หน้า GM เขียนลงไฟล์ใน working copy แล้วเข้าทาง PR เหมือนข้อมูลอื่น

## สิ่งที่ต้องทำในวันต่อฐานจริง (ตามลำดับ)

1. ตั้งฐาน dev / staging / production และ secret
2. สร้าง schema ข้างบนด้วย migration ที่เก็บใน repo
3. เขียนตัวเขียนของ CI: `TableConverter.Convert` แล้ว insert ใน transaction เดียว
4. เขียนตัวอ่าน PostgreSQL ที่คืน `ContentTables` (ต้องเปิดให้สร้าง `ContentTables` จากแถวได้จากโปรเจกต์ตัวเชื่อม) โดยอยู่ในโปรเจกต์ใหม่ที่ห้ามโปรเจกต์กติกาอ้าง
5. test กับฐาน dev: โหลดจากฐานแล้ว `ContentVersion` และ snapshot ตรงกับโหลดจากไฟล์
6. ให้ Web เลือกแหล่งข้อมูลจาก config
7. ระบบบัญชีผู้เล่นและ server แล้วจึงตารางข้อมูลผู้เล่น
8. ย้าย build ที่อยู่ใน browser ขึ้นบัญชีผู้เล่น
9. ตั้ง backup และลองกู้คืนจริง

## ตัวอย่าง query

```sql
-- 1) ไอเทมที่เสริม Fireball: อ้างสกิลตรงๆ หรือดูจาก tag เดียวกัน
WITH v AS (SELECT content_version FROM active_content)
SELECT i.id, i.name
FROM items i JOIN v USING (content_version)
WHERE EXISTS (SELECT 1 FROM item_skills s
              WHERE s.content_version = i.content_version AND s.item_id = i.id AND s.skill_id = 'fireball')
   OR EXISTS (SELECT 1 FROM item_tags it JOIN skill_tags st
                ON st.content_version = it.content_version AND st.tag = it.tag
              WHERE it.content_version = i.content_version AND it.item_id = i.id AND st.skill_id = 'fireball');

-- 2) สกิลของผู้เล่นที่ยังไม่มีไอเทมไหนอ้างหรือมี tag ตรง
SELECT s.id
FROM skills s JOIN active_content v USING (content_version)
WHERE s.document LIKE 'definitions/character/%'
  AND NOT EXISTS (SELECT 1 FROM item_skills i
                  WHERE i.content_version = s.content_version AND i.skill_id = s.id)
  AND NOT EXISTS (SELECT 1 FROM skill_tags st JOIN item_tags it
                    ON it.content_version = st.content_version AND it.tag = st.tag
                  WHERE st.content_version = s.content_version AND st.skill_id = s.id);

-- 3) ไอเทมที่ตัวละคร INT 20 ใส่ได้ (ดูเฉพาะเงื่อนไข int)
SELECT i.id
FROM items i JOIN active_content v USING (content_version)
LEFT JOIN item_requirements r
  ON r.content_version = i.content_version AND r.item_id = i.id AND r.stat = 'int'
WHERE coalesce(r.value, 0) <= 20;

-- 4) ชิ้นของแต่ละเซต
SELECT s.name, p.item_id
FROM item_sets s JOIN active_content v USING (content_version)
JOIN item_set_pieces p ON p.content_version = s.content_version AND p.set_id = s.id;

-- 5) ตัวเลขสมดุลที่เปลี่ยนระหว่างสองเวอร์ชัน
SELECT coalesce(a.document, b.document) AS document, coalesce(a.id, b.id) AS id,
       coalesce(a.param, b.param) AS param, a.base AS before, b.base AS after,
       a.per_level AS per_level_before, b.per_level AS per_level_after
FROM (SELECT * FROM balance_numbers WHERE content_version = :old) a
FULL JOIN (SELECT * FROM balance_numbers WHERE content_version = :new) b
  USING (document, id, param)
WHERE a.base IS DISTINCT FROM b.base OR a.per_level IS DISTINCT FROM b.per_level;
```

- `data/definitions/glossary/` (งาน 52) เป็นคำอธิบายบนหน้าเว็บ ไม่มีกติกาไหนอ่าน จึงถูกยกไปทั้งไฟล์แบบเดียวกับ `definitions/looks/`
