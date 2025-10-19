-- 01_smoke_dryrun.sql  (UTF-8, без BOM)
\set ON_ERROR_STOP on
BEGIN;

DO $$
DECLARE
  v_tax   uuid := gen_random_uuid();
  v_srv   uuid := gen_random_uuid();
  v_pm    uuid := gen_random_uuid();
  v_wh    uuid := gen_random_uuid();
  v_part  uuid := gen_random_uuid();
  v_price1 uuid := gen_random_uuid();
  v_price2 uuid := gen_random_uuid();
BEGIN
  -- ref.taxrate
  INSERT INTO ref.taxrate (taxrateid, code, name, ratepct, validfrom, isactive)
  VALUES (v_tax, 'SMK_TAX20', 'VAT 20%', 20, current_date, true);

  -- ref.serviceoperation
  INSERT INTO ref.serviceoperation (serviceid, code, name, standardhours, baseprice, taxrateid, isactive)
  VALUES (v_srv, 'SMK_SRV01', 'Smoke test service', 1.0, 1000, v_tax, true);

  -- ref.paymentmethod
  INSERT INTO ref.paymentmethod (paymentmethodid, code, name, iscash, isactive)
  VALUES (v_pm, 'SMK_PM', 'Smoke Pay', false, true);

  -- ref.warehouse
  INSERT INTO ref.warehouse (warehouseid, code, name, address, isactive)
  VALUES (v_wh, 'SMK_WH', 'Smoke Warehouse', NULL, true);

  -- ref.part
  INSERT INTO ref.part (partid, sku, name, unit, taxrateid, minstock, isactive)
  VALUES (v_part, 'SMK-PART-1', 'Smoke Part', 'pcs', v_tax, 0, true);

  -- ref.pricelist: сервис
  INSERT INTO ref.pricelist (priceid, pricetype, itemtype, serviceid, partid, price, validfrom, validto, notes)
  VALUES (v_price1, 'Retail', 'Service', v_srv, NULL, 1200, current_date, NULL, 'smoke');

  -- ref.pricelist: запчасть
  INSERT INTO ref.pricelist (priceid, pricetype, itemtype, serviceid, partid, price, validfrom, validto, notes)
  VALUES (v_price2, 'Retail', 'Part', NULL, v_part, 50, current_date, NULL, 'smoke');
END$$;

ROLLBACK;
