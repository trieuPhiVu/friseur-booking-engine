-- ====================================================================
-- BƯỚC 1: BỔ SUNG CÁC CỘT NGHIỆP VỤ MỚI (MẶC ĐỊNH LÀ FALSE)
-- ====================================================================
ALTER TABLE services ADD COLUMN iscutting BOOLEAN NOT NULL DEFAULT FALSE;

UPDATE services
SET iscutting = TRUE
WHERE name ILIKE '%schneiden%' 
   OR name ILIKE '%Schneiden%'
   OR name ILIKE '%Schnitt%';

-- 1. Ca Cắt tóc: Chỉ có Anh Chủ biết cắt -> Giới hạn tại 1 thời điểm bắt buộc = 1
UPDATE services
SET maxparallelslots = 1
WHERE iscutting = TRUE;

-- 2. Ca Hóa chất: Anh Chủ + Bà Chị cùng làm được -> Cho phép gối đầu song song tối đa = 2
UPDATE services
SET maxparallelslots = 2
WHERE ischemical = TRUE;

-- 3. Các ca dịch vụ nhẹ (Gội đầu, Sấy tóc, Augenbrauen, Extra chăm sóc)
-- Cả 3 người (gồm con nhỏ chạy vặt) đều gánh được -> Nâng trần gối đầu lên = 3
UPDATE services
SET maxparallelslots = 3
WHERE ischemical = FALSE AND iscutting = FALSE;