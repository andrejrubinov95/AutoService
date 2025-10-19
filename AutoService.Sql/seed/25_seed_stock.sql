\set ON_ERROR_STOP on
BEGIN;

DO $$
DECLARE r record; v_wh uuid; v_part uuid; v_exists bool;
BEGIN
  SELECT warehouseid INTO v_wh FROM ref.warehouse WHERE code='MAIN' LIMIT 1;
  IF v_wh IS NULL THEN RAISE EXCEPTION 'Warehouse MAIN not found'; END IF;

  -- sku, qty_on_hand
  FOR r IN
    SELECT * FROM (VALUES
      ('FLT-OL-01',  20.0),
      ('FLT-OL-02',  16.0),
      ('OIL-5W30',   24.0),
      ('PAD-FR',     10.0),
      ('PAD-RR',     10.0),
      ('R134A',       8.0),
      ('WPR-SET',    12.0),
      ('FL-COOL',     6.0),
      ('BRK-DOT4',    9.0),
      ('AIR-FLTR',   11.0),
      ('BOLT-M6',   200.0),
      ('WSH-SHAM',   18.0)
    ) AS t(sku, qty)
  LOOP
    SELECT partid INTO v_part FROM ref.part WHERE sku=r.sku LIMIT 1;
    IF v_part IS NULL THEN RAISE EXCEPTION 'Part % not found', r.sku; END IF;

    SELECT true INTO v_exists
      FROM inv.stockbalance
     WHERE warehouseid=v_wh AND partid=v_part
     LIMIT 1;

    IF v_exists THEN
      UPDATE inv.stockbalance
         SET qtyonhand = r.qty,
             qtyreserved = COALESCE(qtyreserved,0),
             recalcdate = now()
       WHERE warehouseid=v_wh AND partid=v_part;
    ELSE
      INSERT INTO inv.stockbalance (warehouseid, partid, qtyonhand, qtyreserved, recalcdate)
      VALUES (v_wh, v_part, r.qty, 0, now());
    END IF;
  END LOOP;
END$$;

COMMIT;
