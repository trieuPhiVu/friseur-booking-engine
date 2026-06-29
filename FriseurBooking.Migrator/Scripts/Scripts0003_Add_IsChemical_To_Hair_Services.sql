-- 1. Mặc định tất cả dịch vụ ban đầu là False
ALTER TABLE services ADD COLUMN ischemical BOOLEAN NOT NULL DEFAULT FALSE;

-- 2. Bật TRUE cho các ca Nhuộm / Tẩy / Phủ mịn (Färben, Tönung, Ansatz Farbe, Blondierung)
UPDATE services
SET ischemical = TRUE
WHERE name ILIKE '%Balayage%' 
   OR name ILIKE '%Farbe%' 
   OR name ILIKE '%Färben%' 
   OR name ILIKE '%Strähnen%' 
   OR name ILIKE '%Blondierung%' 
   OR name ILIKE '%Tönung%';

-- 3. Bật TRUE cho các ca Uốn / Duỗi hóa chất (Dauerwelle, Haarglättung)
UPDATE services
SET ischemical = TRUE
WHERE name ILIKE '%Dauerwelle%' 
   OR name ILIKE '%Kaltwelle%' 
   OR name ILIKE '%Heißwelle%' 
   OR name ILIKE '%Haarglättung%';

-- 4. Bật TRUE cho dịch vụ đặc biệt xài hóa chất ủ ở mục Extra (Keratinbehandlung)
UPDATE services
SET ischemical = TRUE
WHERE name ILIKE '%Keratinbehandlung%';