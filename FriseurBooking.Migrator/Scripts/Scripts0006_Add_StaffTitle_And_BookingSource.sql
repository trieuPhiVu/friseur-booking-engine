-- ====================================================================
-- TICKET 1 (TIMELINE DATA): BỔ SUNG 2 CỘT PHỤC VỤ LIVE SCHEDULER
--   1. staffs.title        -> Chức danh thợ hiển thị trên đầu cột Timeline
--   2. appointments.bookingsource -> Nguồn đặt lịch (badge màu trên khối lịch)
-- Nguyên tắc: ADD COLUMN có DEFAULT để các dòng cũ không bị nổ NOT NULL.
-- ====================================================================

-- --------------------------------------------------------------------
-- BƯỚC 1: CHỨC DANH THỢ (staffs.title)
-- --------------------------------------------------------------------
ALTER TABLE staffs ADD COLUMN title VARCHAR(50) NOT NULL DEFAULT 'Stylist';

-- Thợ ảo "Warteliste" (Sảnh chờ - chưa gán thợ) không phải người thật.
-- Gán nhãn hệ thống để UI cột Sảnh chờ không hiện chức danh "Stylist" gây nhầm.
UPDATE staffs
SET title = 'System'
WHERE id = '00000000-0000-0000-0000-000000000000';

-- --------------------------------------------------------------------
-- BƯỚC 2: NGUỒN ĐẶT LỊCH (appointments.bookingsource)
-- --------------------------------------------------------------------
ALTER TABLE appointments ADD COLUMN bookingsource VARCHAR(20) NOT NULL DEFAULT 'Online';

-- Chốt chặn dữ liệu: chỉ chấp nhận các nguồn hợp lệ
ALTER TABLE appointments
    ADD CONSTRAINT chk_appointments_bookingsource
        CHECK (bookingsource IN ('Online', 'Phone', 'WalkIn', 'Internal'));

-- Backfill lịch cũ: khách vãng lai (iswalkin = TRUE) vốn là nguồn WalkIn
UPDATE appointments
SET bookingsource = 'WalkIn'
WHERE iswalkin = TRUE;
