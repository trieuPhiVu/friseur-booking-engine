-- ====================================================================
-- SEED NHÂN SỰ TIỆM (staffs): 2 thợ THẬT cho Live Scheduler
--   1. Thợ chính  (cắt/tạo kiểu) -> lane cắt do chỉ Anh Chủ đảm nhận
--   2. Thợ chuyên hóa chất (nhuộm/tẩy) -> lane hóa chất
-- Lưu ý: bảng staffs KHÔNG có cột ischemical/iscutting — việc phân lane
-- (cắt vs hóa chất) do CỜ TRÊN DỊCH VỤ (services.ischemical/iscutting)
-- quyết định, ở đây staff chỉ mang NHÃN chức danh (title) hiển thị đầu cột.
-- Dùng UUID cố định + ON CONFLICT DO NOTHING -> chạy lại migration an toàn (idempotent).
-- ====================================================================

-- --------------------------------------------------------------------
-- THỢ 1: THỢ CHÍNH — Anh Chủ, người duy nhất được xếp lane cắt tóc
-- --------------------------------------------------------------------
INSERT INTO staffs (id, name, isactive, title)
VALUES ('11111111-1111-1111-1111-111111111111', 'Hung', TRUE, 'Meister')
    ON CONFLICT (id) DO NOTHING;

-- --------------------------------------------------------------------
-- THỢ 2: THỢ CHUYÊN HÓA CHẤT — phụ trách nhuộm/tẩy (lane hóa chất)
-- --------------------------------------------------------------------
INSERT INTO staffs (id, name, isactive, title)
VALUES ('22222222-2222-2222-2222-222222222222', 'Mai', TRUE, 'Farbspezialistin')
    ON CONFLICT (id) DO NOTHING;
