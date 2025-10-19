\set ON_ERROR_STOP on
BEGIN;

-- на всякий случай (у вас расширение уже стоит)
CREATE EXTENSION IF NOT EXISTS pgcrypto;

-- ===== TaxRate (идемпотентно) =====
DO $$
DECLARE r record; v_id uuid;
BEGIN
  FOR r IN
    SELECT * FROM (VALUES
      ('VAT 20%', 20.0),
      ('VAT 10%', 10.0),
      ('No VAT',   0.0)
    ) AS t(name, ratepct)
  LOOP
    SELECT taxrateid INTO v_id FROM ref.taxrate WHERE lower(name)=lower(r.name) LIMIT 1;
    v_id := ref.upsert_taxrate(v_id, r.name, r.ratepct);
  END LOOP;
END$$;

-- Возьмём id нужных ставок
WITH ids AS (
  SELECT
    (SELECT taxrateid FROM ref.taxrate WHERE lower(name)='vat 20%' LIMIT 1) AS vat20,
    (SELECT taxrateid FROM ref.taxrate WHERE lower(name)='no vat'  LIMIT 1) AS novat
)
SELECT 1 FROM ids;

-- ===== PaymentMethod =====
DO $$
DECLARE r record; v_id uuid;
BEGIN
  FOR r IN
    SELECT * FROM (VALUES
      ('Cash',      true),
      ('Card',      false),
      ('Bank Wire', false)
    ) AS t(name, iscash)
  LOOP
    SELECT paymentmethodid INTO v_id FROM ref.paymentmethod WHERE lower(name)=lower(r.name) LIMIT 1;
    v_id := ref.upsert_paymentmethod(v_id, r.name);
    UPDATE ref.paymentmethod SET iscash = r.iscash WHERE paymentmethodid = v_id;
  END LOOP;
END$$;

-- ===== Warehouse =====
DO $$
DECLARE r record; v_id uuid;
BEGIN
  FOR r IN
    SELECT * FROM (VALUES
      ('MAIN',   'Main Warehouse'),
      ('REMOTE', 'Remote Depot')
    ) AS t(code, name)
  LOOP
    SELECT warehouseid INTO v_id FROM ref.warehouse WHERE code=r.code LIMIT 1;
    v_id := ref.upsert_warehouse(v_id, r.code, r.name);
  END LOOP;
END$$;

-- ===== ServiceOperation =====
DO $$
DECLARE r record; v_id uuid; v_tax uuid;
BEGIN
  FOR r IN
    SELECT * FROM (VALUES
      ('SRV_OIL',   'Oil change',             1500.00, 'VAT 20%'),
      ('SRV_DIAG',  'Computer diagnostics',   1200.00, 'VAT 20%'),
      ('SRV_BRK',   'Brake inspection',       1800.00, 'VAT 20%'),
      ('SRV_ALIGN', 'Wheel alignment',        2500.00, 'VAT 20%'),
      ('SRV_AC',    'AC refill',              2200.00, 'VAT 20%'),
      ('SRV_WASH',  'Body wash',               600.00, 'No VAT')
    ) AS t(code,name,price,taxname)
  LOOP
    SELECT taxrateid INTO v_tax FROM ref.taxrate WHERE lower(name)=lower(r.taxname) LIMIT 1;
    IF v_tax IS NULL THEN RAISE EXCEPTION 'Tax "%" not found', r.taxname; END IF;

    SELECT serviceid INTO v_id FROM ref.serviceoperation WHERE code=r.code LIMIT 1;
    PERFORM ref.upsert_serviceoperation(v_id, r.code, r.name, r.price, v_tax);
  END LOOP;
END$$;

-- ===== Part (SKU) — БЕЗ upsert_part, сразу с taxrateid (NOT NULL) =====
DO $$
DECLARE r record; v_id uuid; v_tax uuid;
BEGIN
  FOR r IN
    SELECT * FROM (VALUES
      -- sku       , name                 , unit , min , tax_name
      ('FLT-OL-01','Oil filter A'        , 'pcs', 10.0, 'VAT 20%'),
      ('FLT-OL-02','Oil filter B'        , 'pcs',  8.0, 'VAT 20%'),
      ('OIL-5W30' ,'Oil 5W-30 4L'        , 'pcs', 12.0, 'VAT 20%'),
      ('PAD-FR'   ,'Brake pads front'    , 'set',  6.0, 'VAT 20%'),
      ('PAD-RR'   ,'Brake pads rear'     , 'set',  6.0, 'VAT 20%'),
      ('R134A'    ,'Refrigerant R134a 1kg','kg',  5.0, 'VAT 20%'),
      ('WSH-SHAM' ,'Shampoo 1L'          , 'pcs', 10.0, 'No VAT'),
      ('BOLT-M6'  ,'Bolt M6x20'          , 'pcs', 50.0, 'No VAT'),
      ('WPR-SET'  ,'Wipers set'          , 'set',  7.0, 'VAT 20%'),
      ('FL-COOL'  ,'Coolant 5L'          , 'pcs',  6.0, 'VAT 20%'),
      ('BRK-DOT4' ,'Brake fluid DOT4 1L' , 'pcs',  8.0, 'VAT 20%'),
      ('AIR-FLTR' ,'Air filter'          , 'pcs',  9.0, 'VAT 20%')
    ) AS t(sku,name,uom,minstock,taxname)
  LOOP
    SELECT taxrateid INTO v_tax FROM ref.taxrate WHERE lower(name)=lower(r.taxname) LIMIT 1;
    IF v_tax IS NULL THEN RAISE EXCEPTION 'Tax "%" not found', r.taxname; END IF;

    SELECT partid INTO v_id FROM ref.part WHERE sku=r.sku LIMIT 1;

    IF v_id IS NULL THEN
      INSERT INTO ref.part (partid, sku, name, unit, taxrateid, minstock, isactive)
      VALUES (gen_random_uuid(), r.sku, r.name, r.uom, v_tax, r.minstock, true);
    ELSE
      UPDATE ref.part
         SET name=r.name, unit=r.uom, minstock=r.minstock, taxrateid=v_tax
       WHERE partid=v_id;
    END IF;
  END LOOP;
END$$;

COMMIT;
