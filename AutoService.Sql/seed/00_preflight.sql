-- 00_preflight.sql (robust, no nested procedures)
\set ON_ERROR_STOP on
BEGIN;

-- 1) Требуемое расширение
DO $$
BEGIN
  IF NOT EXISTS (SELECT 1 FROM pg_extension WHERE extname='pgcrypto') THEN
    RAISE EXCEPTION 'Missing extension: pgcrypto';
  END IF;
END$$;

-- 2) Схемы
DO $$
BEGIN
  PERFORM 1 FROM pg_namespace WHERE nspname='ref';   IF NOT FOUND THEN RAISE EXCEPTION 'Missing schema ref';   END IF;
  PERFORM 1 FROM pg_namespace WHERE nspname='doc';   IF NOT FOUND THEN RAISE EXCEPTION 'Missing schema doc';   END IF;
  PERFORM 1 FROM pg_namespace WHERE nspname='inv';   IF NOT FOUND THEN RAISE EXCEPTION 'Missing schema inv';   END IF;
  PERFORM 1 FROM pg_namespace WHERE nspname='rpt';   IF NOT FOUND THEN RAISE EXCEPTION 'Missing schema rpt';   END IF;
  PERFORM 1 FROM pg_namespace WHERE nspname='audit'; IF NOT FOUND THEN RAISE EXCEPTION 'Missing schema audit'; END IF;
END$$;

-- 3) Таблицы (толерантно к регистру/кавычкам)
DO $$
DECLARE
  t text;
  ok boolean;
BEGIN
  -- ref.*
  FOREACH t IN ARRAY ARRAY['TaxRate','ServiceOperation','PaymentMethod','Warehouse','Part','PriceList'] LOOP
    ok := to_regclass(format('ref."%s"', t)) IS NOT NULL
       OR to_regclass(format('ref.%s', lower(t))) IS NOT NULL
       OR EXISTS (
            SELECT 1 FROM information_schema.tables
            WHERE table_schema='ref' AND table_name ILIKE t
         );
    IF NOT ok THEN
      RAISE EXCEPTION 'Missing table ref.%', t;
    END IF;
  END LOOP;

  -- inv.StockBalance
  ok := to_regclass('inv."StockBalance"') IS NOT NULL
     OR to_regclass('inv.stockbalance')   IS NOT NULL;
  IF NOT ok THEN RAISE EXCEPTION 'Missing table inv.StockBalance'; END IF;

  -- doc.WorkOrder
  ok := to_regclass('doc."WorkOrder"') IS NOT NULL
     OR to_regclass('doc.workorder')   IS NOT NULL;
  IF NOT ok THEN RAISE EXCEPTION 'Missing table doc.WorkOrder'; END IF;
END$$;

-- 4) Функции
DO $$
BEGIN
  IF to_regprocedure('ref.price_get(uuid, text, date)') IS NULL THEN RAISE EXCEPTION 'Missing function ref.price_get'; END IF;
  IF to_regprocedure('ref.tax_calc(uuid, numeric)') IS NULL THEN RAISE EXCEPTION 'Missing function ref.tax_calc'; END IF;
  IF to_regprocedure('inv.inv_inventory_snapshot(timestamptz)') IS NULL THEN RAISE EXCEPTION 'Missing function inv.inv_inventory_snapshot'; END IF;
  IF to_regprocedure('doc.svc_conduct_workorder(uuid)') IS NULL THEN RAISE EXCEPTION 'Missing function doc.svc_conduct_workorder'; END IF;
  IF to_regprocedure('doc.svc_cancel_workorder(uuid)') IS NULL THEN RAISE EXCEPTION 'Missing function doc.svc_cancel_workorder'; END IF;
  IF to_regprocedure('doc.ap_apply_payment(uuid)') IS NULL THEN RAISE EXCEPTION 'Missing function doc.ap_apply_payment'; END IF;
  IF to_regprocedure('doc.ar_apply_payment(uuid)') IS NULL THEN RAISE EXCEPTION 'Missing function doc.ar_apply_payment'; END IF;
  IF to_regprocedure('ref.io_import_pricelist(bytea)') IS NULL THEN RAISE EXCEPTION 'Missing function ref.io_import_pricelist'; END IF;
END$$;

ROLLBACK;
