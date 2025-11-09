-- =========================================================
-- 0. Прелюдия: расширения, search_path, транзакция
-- =========================================================
BEGIN;

CREATE EXTENSION IF NOT EXISTS pgcrypto;  -- для gen_random_uuid()

-- Не трогаем search_path глобально; явные схемы используем везде.

-- =========================================================
-- 1. Чиним ref."Part": добавляем совместимый алиас "PartName"
--    (основа взята из твоего pg_get_viewdef: колонка unit = "UOM")
-- =========================================================
DO $$
BEGIN
  IF EXISTS (SELECT 1 FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace
             WHERE n.nspname='ref' AND c.relname='Part' AND c.relkind='v') THEN
    EXECUTE $v$
      CREATE OR REPLACE VIEW ref."Part" AS
      SELECT
        partid      AS "PartID",
        sku         AS "SKU",
        name        AS "Name",
        name        AS "PartName",        -- совместимость со старым кодом
        unit        AS "UOM",
        taxrateid   AS "TaxRateID",
        minstock    AS "MinStock",
        isactive    AS "IsActive"
      FROM ref.part;
    $v$;
  END IF;
END $$;

-- =========================================================
-- 2. Обеспечиваем наличие doc.poitem.lineno и пересобираем doc."POItem"
-- =========================================================
DO $$
BEGIN
  IF NOT EXISTS (
    SELECT 1 FROM information_schema.columns
    WHERE table_schema='doc' AND table_name='poitem' AND column_name='lineno'
  ) THEN
    EXECUTE 'ALTER TABLE doc.poitem ADD COLUMN lineno integer';
    -- Нумеруем уже существующие строки построчно в разрезе poid
    EXECUTE $u$
      WITH s AS (
        SELECT poitemid, row_number() OVER (PARTITION BY poid ORDER BY poitemid) AS rn
        FROM doc.poitem
      )
      UPDATE doc.poitem p
      SET lineno = s.rn
      FROM s
      WHERE s.poitemid = p.poitemid;
    $u$;
    EXECUTE 'ALTER TABLE doc.poitem ALTER COLUMN lineno SET NOT NULL';
    EXECUTE 'ALTER TABLE doc.poitem ALTER COLUMN lineno SET DEFAULT 1';
  END IF;
END $$;

-- Пересобираем вью (если было) — у тебя оно уже есть, но зафиксируем нужные колонки
DROP VIEW IF EXISTS doc."POItem" CASCADE;

CREATE VIEW doc."POItem"
  ("POItemID","POID","LineNo","PartID","QtyOrdered","UnitPrice","TaxRateID_Override") AS
SELECT
  poitemid,
  poid,
  lineno,
  partid,
  qtyordered,
  unitprice,
  taxrateid_override
FROM doc.poitem;

-- Разрешаем DELETE через вью: приложению достаточно делать DELETE FROM doc."POItem" WHERE "POID"=$1
CREATE OR REPLACE RULE poitem_del AS
ON DELETE TO doc."POItem"
DO INSTEAD
  DELETE FROM doc.poitem
  WHERE poitemid = OLD."POItemID";

-- =========================================================
-- 3. Права (схемы + вью/таблицы). Включаем роли и u_maria.
-- =========================================================
DO $$
BEGIN
  -- схемы
  EXECUTE 'GRANT USAGE ON SCHEMA doc, ref TO role_ap, role_admin, role_read, role_service';
  EXECUTE 'GRANT USAGE ON SCHEMA doc, ref TO u_maria';

  -- чтение справочника Part
  IF EXISTS (SELECT 1 FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace
             WHERE n.nspname='ref' AND c.relname='Part' AND c.relkind='v') THEN
    EXECUTE 'GRANT SELECT ON ref."Part" TO role_ap, role_admin, role_read, role_service, u_maria';
  END IF;

  -- базовая таблица poitem и вьюха POItem
  EXECUTE 'GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE doc.poitem TO role_ap, role_admin, role_read, role_service, u_maria';
  EXECUTE 'GRANT SELECT, DELETE ON TABLE doc."POItem" TO role_ap, role_admin, role_read, role_service, u_maria';
END $$;

-- =========================================================
-- 4. Служебная таблица привязки БД-пользователя к сотруднику
--    + минимальный сотрудник, если нужно
-- =========================================================
CREATE SCHEMA IF NOT EXISTS sec;

CREATE TABLE IF NOT EXISTS sec.user_employee (
  db_user     text PRIMARY KEY,
  employee_id uuid NOT NULL
    REFERENCES ref."Employee"("EmployeeID") ON UPDATE CASCADE
);

-- Если нет сотрудника с фиксированным тестовым ID — создадим
WITH want(id) AS (SELECT '43141180-b503-4dcd-b9e8-9f54b4aff622'::uuid)
INSERT INTO ref."Employee"("EmployeeID","Name","IsActive")
SELECT w.id, 'Test Employee', TRUE
FROM want w
LEFT JOIN ref."Employee" e ON e."EmployeeID"=w.id
WHERE e."EmployeeID" IS NULL;

-- Привязка текущего БД-пользователя и пользователя u_maria к тестовому сотруднику
INSERT INTO sec.user_employee(db_user, employee_id)
VALUES (current_user, '43141180-b503-4dcd-b9e8-9f54b4aff622')
ON CONFLICT (db_user) DO NOTHING;

INSERT INTO sec.user_employee(db_user, employee_id)
VALUES ('u_maria', '43141180-b503-4dcd-b9e8-9f54b4aff622')
ON CONFLICT (db_user) DO NOTHING;

GRANT SELECT ON sec.user_employee TO PUBLIC;

-- =========================================================
-- 5. Минимальные справочники (безопасно и опционально)
--    Если таблиц нет – блоки ничего не сделают.
-- =========================================================
-- Налог
DO $$
BEGIN
  IF EXISTS (SELECT 1 FROM information_schema.tables
             WHERE table_schema='ref' AND table_name='TaxRate') THEN
    EXECUTE $x$
      INSERT INTO ref."TaxRate"("TaxRateID","Name","Rate","IsActive")
      VALUES ('00000000-0000-0000-0000-000000000064','VAT 20%', 0.20, TRUE)
      ON CONFLICT ("TaxRateID") DO NOTHING;
    $x$;
  END IF;
END $$;

-- Метод оплаты
DO $$
BEGIN
  IF EXISTS (SELECT 1 FROM information_schema.tables
             WHERE table_schema='ref' AND table_name='PaymentMethod') THEN
    EXECUTE $x$
      INSERT INTO ref."PaymentMethod"("PaymentMethodID","Name","IsActive")
      VALUES ('00000000-0000-0000-0000-0000000000AA','Cash',TRUE),
             ('00000000-0000-0000-0000-0000000000BB','Card',TRUE)
      ON CONFLICT ("PaymentMethodID") DO NOTHING;
    $x$;
  END IF;
END $$;

-- Поставщик (минимум)
DO $$
BEGIN
  IF EXISTS (SELECT 1 FROM information_schema.tables
             WHERE table_schema='ref' AND table_name='Supplier') THEN
    EXECUTE $x$
      INSERT INTO ref."Supplier"("SupplierID","Name","IsActive")
      VALUES ('00000000-0000-0000-0000-0000000000F0','Test Supplier',TRUE)
      ON CONFLICT ("SupplierID") DO NOTHING;
    $x$;
  END IF;
END $$;

-- =========================================================
-- 6. Номенклатура (2 детали) — через базовую ref.part, чтобы вью ref."Part" их увидела
-- =========================================================
INSERT INTO ref.part (partid, sku, name, unit, taxrateid, minstock, isactive)
VALUES 
  ('11111111-1111-1111-1111-111111111111','OIL-5W30','Масло 5W-30', 'pcs', NULL, 0, TRUE),
  ('22222222-2222-2222-2222-222222222222','FLT-001' ,'Фильтр масляный','pcs', NULL, 0, TRUE)
ON CONFLICT (partid) DO NOTHING;

-- =========================================================
-- 7. Создаём один тестовый Purchase Order + 2 позиции
--    Важно: базовая таблица: doc.purchaseorder / doc.poitem
-- =========================================================
-- Сам заказ
INSERT INTO doc.purchaseorder
  (poid, supplierid, createdby_employeeid, ponumber, podate, status, expecteddate, notes)
VALUES
  ('A0A0A0A0-0000-0000-0000-000000000001'::uuid,
   '00000000-0000-0000-0000-0000000000F0'::uuid,
   '43141180-b503-4dcd-b9e8-9f54b4aff622'::uuid,
   'PO-TEST-001', current_date, 'Draft', current_date + INTERVAL '7 day', 'seed for tests')
ON CONFLICT (poid) DO NOTHING;

-- Позиции
INSERT INTO doc.poitem (poitemid, poid, lineno, partid, qtyordered, unitprice, taxrateid_override)
VALUES
  ('B0B0B0B0-0000-0000-0000-000000000001'::uuid, 'A0A0A0A0-0000-0000-0000-000000000001'::uuid, 1,
   '11111111-1111-1111-1111-111111111111'::uuid, 4, 25.50, NULL),
  ('B0B0B0B0-0000-0000-0000-000000000002'::uuid, 'A0A0A0A0-0000-0000-0000-000000000001'::uuid, 2,
   '22222222-2222-2222-2222-222222222222'::uuid, 2, 9.90, NULL)
ON CONFLICT (poitemid) DO NOTHING;

COMMIT;
