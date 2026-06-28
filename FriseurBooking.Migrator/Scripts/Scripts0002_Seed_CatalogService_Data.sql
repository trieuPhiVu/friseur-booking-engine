-- Script0001_Seed_Services_Data_Final.sql
-- Production Ready cho MVP 4 tuần - Đã fix SortOrder và chuẩn hóa HairLength cho Uốn lạnh

INSERT INTO services (
    id, categoryname, name, hairlength,
    serviceminutes, waitingminutes, stylingminutes, bufferminutes,
    maxparallelslots, displayprice, sortorder
) VALUES
-- === CATEGORY: DAMEN ===
(gen_random_uuid(), 'Damen', 'Waschen, schneiden, fönen, Styling', 'Kurz', 25, 0, 20, 15, 1, '35 €', 1),
(gen_random_uuid(), 'Damen', 'Waschen, schneiden, fönen, Styling', 'Mittel', 30, 0, 20, 10, 1, '40 €', 1),
(gen_random_uuid(), 'Damen', 'Waschen, schneiden, fönen, Styling', 'Lang', 40, 0, 30, 20, 1, '47 €', 1),

(gen_random_uuid(), 'Damen', 'Balayage mit Tönung Ansatz/Längen', 'All', 60, 75, 60, 45, 1, '159 €', 2),
(gen_random_uuid(), 'Damen', 'Balayage mit Tönung Längen', 'All', 60, 60, 60, 30, 1, '139 €', 3),

(gen_random_uuid(), 'Damen', 'Ansatz Farbe', 'All', 20, 30, 25, 15, 1, 'ab 25 €', 4),
(gen_random_uuid(), 'Damen', 'Färben', 'Kurz', 20, 30, 25, 15, 1, '40 €', 5),
(gen_random_uuid(), 'Damen', 'Färben', 'Mittel', 25, 35, 45, 15, 1, '48 €', 5),
(gen_random_uuid(), 'Damen', 'Färben', 'Lang', 30, 45, 45, 30, 1, 'ab 58 €', 5),

(gen_random_uuid(), 'Damen', 'Strähnen ganzen Kopf', 'Kurz', 35, 35, 35, 15, 1, '48 €', 6),
(gen_random_uuid(), 'Damen', 'Strähnen ganzen Kopf', 'Mittel', 45, 45, 35, 25, 1, '68 €', 6),
(gen_random_uuid(), 'Damen', 'Strähnen ganzen Kopf', 'Lang', 60, 45, 45, 30, 1, 'ab 88 €', 6),

(gen_random_uuid(), 'Damen', 'Strähnen halben Kopf', 'Kurz', 25, 35, 20, 10, 1, '28 €', 7),
(gen_random_uuid(), 'Damen', 'Strähnen halben Kopf', 'Mittel', 30, 35, 35, 20, 1, '38 €', 7),
(gen_random_uuid(), 'Damen', 'Strähnen halben Kopf', 'Lang', 40, 40, 45, 25, 1, '48 €', 7),

(gen_random_uuid(), 'Damen', 'Haubensträhnen', 'All', 30, 30, 30, 30, 1, '35 €', 8),
(gen_random_uuid(), 'Damen', 'Blondierung', 'All', 40, 45, 45, 20, 1, 'ab 30 €', 9),

(gen_random_uuid(), 'Damen', 'Tönung', 'Kurz', 20, 30, 25, 15, 1, '30 €', 10),
(gen_random_uuid(), 'Damen', 'Tönung', 'Mittel', 25, 35, 45, 15, 1, '38 €', 10),
(gen_random_uuid(), 'Damen', 'Tönung', 'Lang', 30, 45, 45, 30, 1, 'ab 48 €', 10),

(gen_random_uuid(), 'Damen', 'Dauerwelle / Kaltwelle', 'Kurz', 30, 45, 30, 15, 1, '33 €', 11),
(gen_random_uuid(), 'Damen', 'Dauerwelle / Kaltwelle', 'Mittel', 35, 45, 45, 25, 1, '43 €', 11),
(gen_random_uuid(), 'Damen', 'Dauerwelle / Kaltwelle', 'Lang', 40, 60, 50, 30, 1, '53 €', 11),

(gen_random_uuid(), 'Damen', 'Dauerwelle / Heißwelle', 'Kurz', 40, 60, 50, 30, 1, 'ab 125 €', 12),
(gen_random_uuid(), 'Damen', 'Dauerwelle / Heißwelle', 'Lang', 50, 75, 60, 55, 1, 'ab 165 €', 12),

(gen_random_uuid(), 'Damen', 'Dauerhafte Haarglättung', 'Kurz', 40, 60, 50, 30, 1, 'ab 95 €', 13),
(gen_random_uuid(), 'Damen', 'Dauerhafte Haarglättung', 'Lang', 60, 75, 60, 45, 1, 'ab 150 €', 13),

(gen_random_uuid(), 'Damen', 'Highlights', 'All', 20, 0, 0, 10, 1, 'pro Folie 4,5 €', 14),
(gen_random_uuid(), 'Damen', 'Trockenhaarschnitt', 'All', 20, 0, 0, 10, 2, '25 €', 15),

-- === CATEGORY: HERREN ===
(gen_random_uuid(), 'Herren', 'Waschen, Schneiden, Styling', 'All', 15, 0, 30, 15, 1, 'ab 35 €', 16),
(gen_random_uuid(), 'Herren', 'Nasshaarschnitt', 'All', 20, 0, 10, 0, 2, '25 €', 17),
(gen_random_uuid(), 'Herren', 'Trockenhaarschnitt', 'All', 20, 0, 0, 10, 2, '17 €', 18),
(gen_random_uuid(), 'Herren', 'Maschinenschnitt', 'All', 15, 0, 0, 15, 2, '12 €', 19),
(gen_random_uuid(), 'Herren', 'Dauerwelle', 'All', 30, 45, 30, 15, 1, 'ab 40 €', 20),
(gen_random_uuid(), 'Herren', 'Haartattoo', 'All', 20, 0, 0, 10, 2, 'pro Seite 10 €', 21),

-- === CATEGORY: KINDER ===
(gen_random_uuid(), 'Kinder', 'Jungen Trockenhaarschnitt (bis 12J)', 'All', 20, 0, 0, 10, 2, '15 €', 22),
(gen_random_uuid(), 'Kinder', 'Jungen Nasshaarschnitt (bis 12J)', 'All', 20, 0, 10, 0, 2, '21 €', 23),
(gen_random_uuid(), 'Kinder', 'Mädchen Trockenhaarschnitt (bis 12J)', 'All', 20, 0, 0, 10, 2, '20 €', 24),
(gen_random_uuid(), 'Kinder', 'Mädchen Nasshaarschnitt (bis 12J)', 'All', 25, 0, 20, 15, 1, '28 €', 25),

-- === CATEGORY: AUGENBRAUEN ===
(gen_random_uuid(), 'Augenbrauen', 'Combo: Färben, zupfen & Wimpern', 'All', 25, 0, 0, 5, 2, '23 €', 26),
(gen_random_uuid(), 'Augenbrauen', 'Augenbrauen färben', 'All', 15, 0, 0, 15, 2, '10 €', 27),
(gen_random_uuid(), 'Augenbrauen', 'Wimpern färben', 'All', 15, 0, 0, 15, 2, '10 €', 28),
(gen_random_uuid(), 'Augenbrauen', 'Augenbrauen zupfen', 'All', 15, 0, 0, 15, 2, '8 €', 29),

-- === CATEGORY: EXTRA ===
(gen_random_uuid(), 'Extra', 'Keratinbehandlung', 'All', 40, 45, 25, 10, 1, 'ab 30 €', 30),
(gen_random_uuid(), 'Extra', 'Kopfmassage & Haarwasser', 'All', 20, 0, 0, 10, 1, '23 €', 31),
(gen_random_uuid(), 'Extra', 'Haarwasser / Haarkur', 'All', 15, 0, 0, 15, 1, '12 €', 32);