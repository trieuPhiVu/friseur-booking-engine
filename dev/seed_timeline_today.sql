-- ============================================================================
-- DEV SEED — Lịch hẹn test cho Live Scheduler (Timeline)
--
-- Mục đích: nhồi dữ liệu mẫu để xem UI Blazor (/scheduler) render khối lịch
--           ĐÚNG chưa — trước khi có kéo-thả. KHÔNG phải migration DbUp:
--           đặt ngoài FriseurBooking.Migrator/Scripts nên không bị embed/chạy tự động.
--
-- Đặc tính:
--   • Date-relative: mọi ca gắn vào CURRENT_DATE theo giờ Europe/Berlin
--     -> chạy lại NGÀY NÀO cũng ra "hôm nay", không bị lỗi thời.
--   • Idempotent: xóa sạch dữ liệu test cũ (prefix uuid '5eed') rồi chèn lại.
--   • Phase-ends tính TỪ CHÍNH service minutes -> khối 3-phase vẽ khớp DB.
--
-- Cách chạy (Postgres dev trong docker):
--   docker exec -i postgres-dev psql -U postgres -d FriseurBooking < dev/seed_timeline_today.sql
-- ============================================================================

-- CURRENT_DATE phải là "hôm nay theo Đức" -> ép session về Berlin trước.
SET TIME ZONE 'Europe/Berlin';

BEGIN;

-- --------------------------------------------------------------------------
-- 1) DỌN DẸP DỮ LIỆU TEST CŨ (appointments trước vì FK -> customers)
-- --------------------------------------------------------------------------
DELETE FROM appointments WHERE id::text LIKE 'a5eed%';
DELETE FROM customers    WHERE id::text LIKE 'c5eed%';

-- --------------------------------------------------------------------------
-- 2) KHÁCH HÀNG TEST (tên đa dạng để kiểm GDPR mask: "Alexandra Müller"->"Alexandra M.",
--    tên 1 từ "Gabi" giữ nguyên, tên 3 từ "Hans Peter Becker"->"Hans P.")
-- --------------------------------------------------------------------------
INSERT INTO customers (id, fullname, phone, email, noshowcount, createdat) VALUES
  ('c5eed001-0000-0000-0000-000000000001', 'Alexandra Müller',  '+49 900 000 0001', 'alex@test.local',   0, now()),
  ('c5eed002-0000-0000-0000-000000000002', 'Bernd Schmidt',     '+49 900 000 0002', 'bernd@test.local',  0, now()),
  ('c5eed003-0000-0000-0000-000000000003', 'Christina Weber',   '+49 900 000 0003', 'chris@test.local',  0, now()),
  ('c5eed004-0000-0000-0000-000000000004', 'Dieter Fischer',    '+49 900 000 0004', 'dieter@test.local', 0, now()),
  ('c5eed005-0000-0000-0000-000000000005', 'Elena Wagner',      '+49 900 000 0005', 'elena@test.local',  0, now()),
  ('c5eed006-0000-0000-0000-000000000006', 'Farhan Yıldız',     '+49 900 000 0006', 'farhan@test.local', 1, now()),
  ('c5eed007-0000-0000-0000-000000000007', 'Gabi',              '+49 900 000 0007', 'gabi@test.local',   0, now()),
  ('c5eed008-0000-0000-0000-000000000008', 'Hans Peter Becker', '+49 900 000 0008', 'hans@test.local',   2, now());

-- --------------------------------------------------------------------------
-- 3) LỊCH HẸN — nạp qua "plan" rồi JOIN services để lấy đúng phase minutes.
--    Cột join dịch vụ = (name, hairlength, categoryname) -> khớp duy nhất 1 row.
--    Giờ bắt đầu (start_hm) là GIỜ TREO TƯỜNG BERLIN của hôm nay.
-- --------------------------------------------------------------------------
WITH plan (apptid, custid, staffid, svc_name, svc_len, svc_cat, start_hm, status, src, walkin) AS (
  VALUES
    -- === CỘT HUNG (thợ chính, id 1111...) =================================
    ('a5eed001-0000-0000-0000-000000000001', 'c5eed002-0000-0000-0000-000000000002', '11111111-1111-1111-1111-111111111111',
       'Waschen, Schneiden, Styling',        'All',    'Herren', '09:00', 'Done',      'WalkIn', TRUE),   -- đã xong
    ('a5eed002-0000-0000-0000-000000000002', 'c5eed003-0000-0000-0000-000000000003', '11111111-1111-1111-1111-111111111111',
       'Waschen, schneiden, fönen, Styling', 'Mittel', 'Damen',  '10:00', 'Confirmed', 'Online', FALSE),  -- QUÁ GIỜ -> overdue nháy
    ('a5eed003-0000-0000-0000-000000000003', 'c5eed007-0000-0000-0000-000000000007', '11111111-1111-1111-1111-111111111111',
       'Trockenhaarschnitt',                 'All',    'Damen',  '11:30', 'NoShow',    'Phone',  FALSE),  -- badge NoShow + tên 1 từ
    ('a5eed004-0000-0000-0000-000000000004', 'c5eed004-0000-0000-0000-000000000004', '11111111-1111-1111-1111-111111111111',
       'Waschen, schneiden, fönen, Styling', 'Mittel', 'Damen',  '16:00', 'Confirmed', 'Online', FALSE),  -- quanh giờ hiện tại -> live
    ('a5eed005-0000-0000-0000-000000000005', 'c5eed008-0000-0000-0000-000000000008', '11111111-1111-1111-1111-111111111111',
       'Waschen, Schneiden, Styling',        'All',    'Herren', '17:30', 'Confirmed', 'WalkIn', TRUE),   -- tương lai

    -- === CỘT MAI (thợ hóa chất, id 2222...) ==============================
    ('a5eed006-0000-0000-0000-000000000006', 'c5eed001-0000-0000-0000-000000000001', '22222222-2222-2222-2222-222222222222',
       'Balayage mit Tönung Ansatz/Längen',  'All',    'Damen',  '09:30', 'Done',      'Online', FALSE),  -- 3-phase LỚN 195'
    ('a5eed007-0000-0000-0000-000000000007', 'c5eed005-0000-0000-0000-000000000005', '22222222-2222-2222-2222-222222222222',
       'Färben',                             'Mittel', 'Damen',  '11:00', 'Done',      'Online', FALSE),  -- CHỒNG Balayage -> tách lane
    ('a5eed008-0000-0000-0000-000000000008', 'c5eed006-0000-0000-0000-000000000006', '22222222-2222-2222-2222-222222222222',
       'Strähnen halben Kopf',               'Mittel', 'Damen',  '15:30', 'Confirmed', 'Online', FALSE),  -- live 3-phase

    -- === WARTELISTE (chưa gán thợ, id 0000...) -> đổ vào inbox sidebar ====
    ('a5eed009-0000-0000-0000-000000000009', 'c5eed003-0000-0000-0000-000000000003', '00000000-0000-0000-0000-000000000000',
       'Färben',                             'Lang',   'Damen',  '13:00', 'Confirmed', 'Online', FALSE),
    ('a5eed00a-0000-0000-0000-00000000000a', 'c5eed006-0000-0000-0000-000000000006', '00000000-0000-0000-0000-000000000000',
       'Waschen, Schneiden, Styling',        'All',    'Herren', '14:00', 'Confirmed', 'Phone',  FALSE),
    ('a5eed00b-0000-0000-0000-00000000000b', 'c5eed004-0000-0000-0000-000000000004', '00000000-0000-0000-0000-000000000000',
       'Blondierung',                        'All',    'Damen',  '16:30', 'Confirmed', 'Online', FALSE)
)
INSERT INTO appointments (
    id, customerid, serviceid, staffid, token,
    starttime, serviceend, waitingend, endtime,
    priceatbooking, status, iswalkin, notesfromcustomer, bookingsource, createdat
)
SELECT
    p.apptid::uuid,
    p.custid::uuid,
    s.id,
    p.staffid::uuid,
    gen_random_uuid()::text,                                                   -- token unique
    t.start_ts,                                                                -- starttime (UTC, đã đổi từ Berlin)
    t.start_ts + make_interval(mins => s.serviceminutes),                      -- serviceend
    t.start_ts + make_interval(mins => s.serviceminutes + s.waitingminutes),   -- waitingend
    t.start_ts + make_interval(mins => s.serviceminutes + s.waitingminutes + s.stylingminutes), -- endtime
    s.displayprice,
    p.status,
    p.walkin,
    NULL,
    p.src,
    now()
FROM plan p
JOIN services s
      ON s.name = p.svc_name AND s.hairlength = p.svc_len AND s.categoryname = p.svc_cat
CROSS JOIN LATERAL (
    -- Giờ treo tường Berlin hôm nay -> timestamptz (Postgres tự quy về UTC lưu trữ)
    SELECT ((CURRENT_DATE + p.start_hm::time) AT TIME ZONE 'Europe/Berlin') AS start_ts
) t;

COMMIT;

-- --------------------------------------------------------------------------
-- 4) BÁO CÁO NHANH: đếm ca theo cột thợ để xác nhận seed thành công
-- --------------------------------------------------------------------------
SELECT st.name AS tho, COUNT(*) AS so_ca
FROM appointments a
JOIN staffs st ON a.staffid = st.id
WHERE a.id::text LIKE 'a5eed%'
GROUP BY st.name
ORDER BY st.name;
