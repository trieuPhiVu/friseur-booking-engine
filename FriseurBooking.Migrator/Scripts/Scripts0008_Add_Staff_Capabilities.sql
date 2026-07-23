-- ====================================================================
-- THÊM NĂNG LỰC (CAPABILITY) CHO THỢ THẬT
--   Trước đây việc phân lane (cắt / hóa chất) chỉ dựa cờ TRÊN DỊCH VỤ và
--   một pool tổng ảo (TotalStaffOnShift=3). Từ nay Engine soi TỪNG THỢ:
--   một ca chỉ hợp lệ khi có thợ ĐÚNG NĂNG LỰC còn rảnh trọn khối active.
--   -> staffs phải mang cờ năng lực để Engine lọc ứng viên.
--
--   iscutting  = TRUE: thợ được xếp lane cắt (Anh Chủ / Meister)
--   ischemical = TRUE: thợ được xếp lane hóa chất (nhuộm/tẩy)
--   Thợ không cờ nào = generic (gội/sấy/tạo kiểu đơn) — ai cũng nhận được.
-- Idempotent: DEFAULT FALSE + UPDATE theo UUID cố định -> chạy lại an toàn.
-- ====================================================================

ALTER TABLE staffs ADD COLUMN IF NOT EXISTS iscutting  BOOLEAN NOT NULL DEFAULT FALSE;
ALTER TABLE staffs ADD COLUMN IF NOT EXISTS ischemical BOOLEAN NOT NULL DEFAULT FALSE;

-- THỢ CHÍNH (Hung, Meister) -> lane cắt
UPDATE staffs SET iscutting = TRUE
WHERE id = '11111111-1111-1111-1111-111111111111';

-- THỢ CHUYÊN HÓA CHẤT (Mai, Farbspezialistin) -> lane hóa chất
UPDATE staffs SET ischemical = TRUE
WHERE id = '22222222-2222-2222-2222-222222222222';
