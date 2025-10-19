-- =====================================================================
-- 04_functions_procedures.sql  (PostgreSQL) — AutoService
-- Требуется pgcrypto (gen_random_uuid()).
-- =====================================================================

BEGIN;

CREATE EXTENSION IF NOT EXISTS pgcrypto;

-- Цена на дату: сначала из ref."PriceList", иначе BasePrice (для услуг)
CREATE OR REPLACE FUNCTION ref.price_get(p_item uuid, p_type text, p_on date)
RETURNS numeric
LANGUAGE sql
AS $$
WITH pr AS (
  SELECT "Price" AS price
  FROM ref."PriceList"
  WHERE "ItemType" = p_type
    AND ( (p_type='Service' AND "ServiceID" = p_item)
       OR (p_type='Part'    AND "PartID"   = p_item) )
    AND "ValidFrom" <= p_on
    AND ("ValidTo" IS NULL OR "ValidTo" >= p_on)
  ORDER BY "ValidFrom" DESC
  LIMIT 1
)
SELECT COALESCE(
  (SELECT price FROM pr),
  CASE WHEN p_type='Service'
       THEN (SELECT "BasePrice" FROM ref."ServiceOperation" WHERE "ServiceID" = p_item)
       ELSE 0
  END
);
$$;

-- Налог: сумма * ставка/100, округление до копеек (динамическая проверка наличия таблицы)
CREATE OR REPLACE FUNCTION ref.tax_calc(p_taxrate uuid, p_amount numeric)
RETURNS numeric
LANGUAGE plpgsql
AS $$
DECLARE
  v_rate numeric := 0;
BEGIN
  IF p_taxrate IS NULL OR p_amount IS NULL THEN
    RETURN 0;
  END IF;

  -- Если таблицы нет (или схема не видна), возвращаем 0 — пусть бизнес-логика решает дальше
  IF to_regclass('ref."TaxRate"') IS NULL THEN
    RETURN 0;
  END IF;

  EXECUTE 'SELECT "RatePct" FROM ref."TaxRate" WHERE "TaxRateID" = $1'
    INTO v_rate
    USING p_taxrate;

  RETURN round(p_amount * COALESCE(v_rate,0) / 100.0, 2);
END
$$;

-- Служебно: безопасное уменьшение резерва
CREATE OR REPLACE FUNCTION inv._decrease_reserve(p_wh uuid, p_part uuid, p_qty numeric)
RETURNS void
LANGUAGE plpgsql
AS $$
BEGIN
  UPDATE inv."StockBalance"
     SET "QtyReserved" = GREATEST("QtyReserved" - COALESCE(p_qty,0), 0),
         "RecalcDate"  = now()
   WHERE "WarehouseID" = p_wh
     AND "PartID"      = p_part;
END
$$;

-- Провести наряд: проверки остатков и списание OUT по doc."WOPart"
CREATE OR REPLACE FUNCTION doc.svc_conduct_workorder(p_wo uuid)
RETURNS void
LANGUAGE plpgsql
AS $$
DECLARE
  r RECORD;
  v_status text;
BEGIN
  SELECT "Status" INTO v_status FROM doc."WorkOrder" WHERE "WOID" = p_wo;
  IF v_status IS NULL THEN
    RAISE EXCEPTION 'WorkOrder % not found', p_wo;
  END IF;
  IF v_status NOT IN ('Draft','InProgress') THEN
    RAISE EXCEPTION 'WorkOrder % must be Draft/InProgress (current: %)', p_wo, v_status;
  END IF;

  FOR r IN
    SELECT wp."WOPartID", wp."WarehouseID", wp."PartID", wp."QtyUsed",
           COALESCE(wp."PricePerUnit", 0) AS unitprice
    FROM doc."WOPart" wp
    WHERE wp."WOID" = p_wo
  LOOP
    PERFORM 1 FROM inv."StockBalance"
      WHERE "WarehouseID" = r."WarehouseID" AND "PartID" = r."PartID"
      FOR UPDATE;

    IF (SELECT COALESCE("QtyOnHand",0) - COALESCE("QtyReserved",0)
        FROM inv."StockBalance"
        WHERE "WarehouseID" = r."WarehouseID" AND "PartID" = r."PartID") < r."QtyUsed" THEN
      RAISE EXCEPTION 'Not enough stock for part % on warehouse %', r."PartID", r."WarehouseID";
    END IF;
  END LOOP;

  FOR r IN
    SELECT wp."WOPartID", wp."WarehouseID", wp."PartID", wp."QtyUsed",
           COALESCE(wp."PricePerUnit", 0) AS unitprice
    FROM doc."WOPart" wp
    WHERE wp."WOID" = p_wo
  LOOP
    INSERT INTO inv."StockMovement"
      ("StockMoveID","WarehouseID","PartID","MoveType","Qty","UnitPrice",
       "MoveDateTime","SourceDocType","SourceDocID","Notes")
    VALUES
      (gen_random_uuid(), r."WarehouseID", r."PartID", 'OUT', r."QtyUsed", r.unitprice,
       now(), 'WOPart', r."WOPartID", 'WO conduct');

    PERFORM inv._decrease_reserve(r."WarehouseID", r."PartID", r."QtyUsed");
  END LOOP;

  UPDATE doc."WorkOrder" SET "Status" = 'Done' WHERE "WOID" = p_wo;
END
$$;

-- Отмена проведения наряда
CREATE OR REPLACE FUNCTION doc.svc_cancel_workorder(p_wo uuid)
RETURNS void
LANGUAGE plpgsql
AS $$
BEGIN
  DELETE FROM inv."StockMovement"
   WHERE "SourceDocType" = 'WOPart'
     AND "SourceDocID" IN (SELECT "WOPartID" FROM doc."WOPart" WHERE "WOID" = p_wo);

  UPDATE doc."WorkOrder" SET "Status" = 'InProgress' WHERE "WOID" = p_wo;
END
$$;

-- Инвентаризация (снимок времени)
CREATE OR REPLACE FUNCTION inv.inv_inventory_snapshot(p_at timestamptz)
RETURNS void
LANGUAGE plpgsql
AS $$
BEGIN
  UPDATE inv."StockBalance" SET "RecalcDate" = COALESCE(p_at, now());
END
$$;

-- AR/AP подтверждение платежей (минимальная валидация)
CREATE OR REPLACE FUNCTION doc.ar_apply_payment(p_pay uuid)
RETURNS void
LANGUAGE plpgsql
AS $$
DECLARE v_exists boolean;
BEGIN
  SELECT EXISTS (SELECT 1 FROM doc."CustomerPayment" WHERE "CustPayID" = p_pay) INTO v_exists;
  IF NOT v_exists THEN
    RAISE EXCEPTION 'CustomerPayment % not found', p_pay;
  END IF;
END
$$;

CREATE OR REPLACE FUNCTION doc.ap_apply_payment(p_pay uuid)
RETURNS void
LANGUAGE plpgsql
AS $$
DECLARE v_exists boolean;
BEGIN
  SELECT EXISTS (SELECT 1 FROM doc."SupplierPayment" WHERE "SuppPayID" = p_pay) INTO v_exists;
  IF NOT v_exists THEN
    RAISE EXCEPTION 'SupplierPayment % not found', p_pay;
  END IF;
END
$$;

-- Импорт прайса (заглушка)
CREATE OR REPLACE FUNCTION ref.io_import_pricelist(p_csv bytea)
RETURNS int
LANGUAGE plpgsql
AS $$
BEGIN
  RETURN 0;
END
$$;

COMMIT;
