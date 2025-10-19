\set ON_ERROR_STOP on
BEGIN;

-- Services prices
DO $$
DECLARE r record; v_id uuid; v_price uuid; v_from date := current_date;
BEGIN
  FOR r IN
    SELECT * FROM (VALUES
      ('SRV_OIL',   1800.00),
      ('SRV_DIAG',  1500.00),
      ('SRV_BRK',   2200.00),
      ('SRV_ALIGN', 2800.00),
      ('SRV_AC',    2500.00),
      ('SRV_WASH',   700.00)
    ) AS t(code, price)
  LOOP
    SELECT serviceid INTO v_id FROM ref.serviceoperation WHERE code=r.code LIMIT 1;
    IF v_id IS NULL THEN RAISE EXCEPTION 'Service % not found', r.code; END IF;

    SELECT priceid INTO v_price
      FROM ref.pricelist
     WHERE itemtype='Service' AND serviceid=v_id AND validfrom=v_from
     LIMIT 1;

    v_price := ref.upsert_pricelist(v_price, 'Service', v_id, NULL, r.price, v_from, NULL);
  END LOOP;
END$$;

-- Parts prices
DO $$
DECLARE r record; v_id uuid; v_price uuid; v_from date := current_date;
BEGIN
  FOR r IN
    SELECT * FROM (VALUES
      ('FLT-OL-01',  350.00),
      ('FLT-OL-02',  420.00),
      ('OIL-5W30',  1900.00),
      ('PAD-FR',    2600.00),
      ('PAD-RR',    2400.00),
      ('R134A',      950.00),
      ('WPR-SET',   1200.00),
      ('FL-COOL',   1100.00),
      ('BRK-DOT4',   650.00),
      ('AIR-FLTR',   700.00),
      ('BOLT-M6',      8.00),
      ('WSH-SHAM',   250.00)
    ) AS t(sku, price)
  LOOP
    SELECT partid INTO v_id FROM ref.part WHERE sku=r.sku LIMIT 1;
    IF v_id IS NULL THEN RAISE EXCEPTION 'Part % not found', r.sku; END IF;

    SELECT priceid INTO v_price
      FROM ref.pricelist
     WHERE itemtype='Part' AND partid=v_id AND validfrom=v_from
     LIMIT 1;

    v_price := ref.upsert_pricelist(v_price, 'Part', NULL, v_id, r.price, v_from, NULL);
  END LOOP;
END$$;

COMMIT;
