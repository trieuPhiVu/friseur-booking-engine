INSERT INTO staffs (id, name, isactive)
VALUES ('00000000-0000-0000-0000-000000000000', 'Warteliste (Noch nicht zugewiesen)', TRUE)
    ON CONFLICT (Id) DO NOTHING;