\set ON_ERROR_STOP on
BEGIN;

-- Соберём ID справочников из вьюх (удобнее читать)
CREATE TEMP TABLE _ids AS
SELECT
  (SELECT "WarehouseID" FROM ref."Warehouse"        WHERE "Code"='MAIN'   LIMIT 1) AS wh_main,
  (SELECT "PartID"     FROM ref."Part"             WHERE "SKU"='OIL-5W30' LIMIT 1) AS p_oil,
  (SELECT "PartID"     FROM ref."Part"             WHERE "SKU"='FLT-OL-01'LIMIT 1) AS p_filter,
  (SELECT "PartID"     FROM ref."Part"             WHERE "SKU"='PAD-FR'   LIMIT 1) AS p_padfr,
  (SELECT "ServiceID"  FROM ref."ServiceOperation" WHERE "Code"='SRV_OIL' LIMIT 1) AS s_oil,
  (SELECT "ServiceID"  FROM ref."ServiceOperation" WHERE "Code"='SRV_BRK' LIMIT 1) AS s_brk;

DO $$
DECLARE 
  ids RECORD;

  -- flags по колонкам базовых таблиц (на всякий случай)
  cust_has_type     boolean;
  cust_has_isactive boolean;
  cust_has_code     boolean;
  veh_has_isactive  boolean;

  cust_john uuid;
  cust_anna uuid;
  veh_john  uuid;
  veh_anna  uuid;

  wo1 uuid;  -- Oil + filter
  wo2 uuid;  -- Brake + front pads

  v_price numeric;
BEGIN
  SELECT * INTO ids FROM _ids;
  IF ids.wh_main  IS NULL THEN RAISE EXCEPTION 'Warehouse MAIN not found'; END IF;
  IF ids.s_oil    IS NULL THEN RAISE EXCEPTION 'Service SRV_OIL not found'; END IF;
  IF ids.s_brk    IS NULL THEN RAISE EXCEPTION 'Service SRV_BRK not found'; END IF;
  IF ids.p_oil    IS NULL THEN RAISE EXCEPTION 'Part OIL-5W30 not found'; END IF;
  IF ids.p_filter IS NULL THEN RAISE EXCEPTION 'Part FLT-OL-01 not found'; END IF;
  IF ids.p_padfr  IS NULL THEN RAISE EXCEPTION 'Part PAD-FR not found'; END IF;

  -- Какие поля обязательны в ref.customer/ref.vehicle
  SELECT EXISTS (SELECT 1 FROM information_schema.columns 
                 WHERE table_schema='ref' AND table_name='customer' AND column_name='type')
    INTO cust_has_type;
  SELECT EXISTS (SELECT 1 FROM information_schema.columns 
                 WHERE table_schema='ref' AND table_name='customer' AND column_name='isactive')
    INTO cust_has_isactive;
  SELECT EXISTS (SELECT 1 FROM information_schema.columns 
                 WHERE table_schema='ref' AND table_name='customer' AND column_name='code')
    INTO cust_has_code;
  SELECT EXISTS (SELECT 1 FROM information_schema.columns 
                 WHERE table_schema='ref' AND table_name='vehicle' AND column_name='isactive')
    INTO veh_has_isactive;

  ----------------------------------------------------------------
  -- Клиенты (БАЗОВАЯ ТАБЛИЦА: ref.customer, нижний регистр!)
  ----------------------------------------------------------------
  SELECT customerid INTO cust_john FROM ref.customer WHERE lower(name)=lower('John Smith') LIMIT 1;
  IF cust_john IS NULL THEN
    cust_john := gen_random_uuid();
    EXECUTE format(
      'INSERT INTO ref.customer(%s) VALUES (%s)',
      -- колонки
      array_to_string(ARRAY[
        'customerid','name'
        ] 
        || CASE WHEN cust_has_type     THEN ARRAY['type']     ELSE ARRAY[]::text[] END
        || CASE WHEN cust_has_isactive THEN ARRAY['isactive'] ELSE ARRAY[]::text[] END
        || CASE WHEN cust_has_code     THEN ARRAY['code']     ELSE ARRAY[]::text[] END
      , ','),
      -- значения
      array_to_string(ARRAY[
        format('%L::uuid', cust_john::text),
        format('%L', 'John Smith')
        ]
        || CASE WHEN cust_has_type     THEN ARRAY[format('%L','Person')]    ELSE ARRAY[]::text[] END
        || CASE WHEN cust_has_isactive THEN ARRAY['TRUE']                   ELSE ARRAY[]::text[] END
        || CASE WHEN cust_has_code     THEN ARRAY[format('%L','CUST_JOHN')] ELSE ARRAY[]::text[] END
      , ',')
    );
  END IF;

  SELECT customerid INTO cust_anna FROM ref.customer WHERE lower(name)=lower('Anna Petrova') LIMIT 1;
  IF cust_anna IS NULL THEN
    cust_anna := gen_random_uuid();
    EXECUTE format(
      'INSERT INTO ref.customer(%s) VALUES (%s)',
      array_to_string(ARRAY['customerid','name']
        || CASE WHEN cust_has_type     THEN ARRAY['type']     ELSE ARRAY[]::text[] END
        || CASE WHEN cust_has_isactive THEN ARRAY['isactive'] ELSE ARRAY[]::text[] END
        || CASE WHEN cust_has_code     THEN ARRAY['code']     ELSE ARRAY[]::text[] END
      , ','),
      array_to_string(ARRAY[
        format('%L::uuid', cust_anna::text),
        format('%L', 'Anna Petrova')
        ]
        || CASE WHEN cust_has_type     THEN ARRAY[format('%L','Person')]     ELSE ARRAY[]::text[] END
        || CASE WHEN cust_has_isactive THEN ARRAY['TRUE']                    ELSE ARRAY[]::text[] END
        || CASE WHEN cust_has_code     THEN ARRAY[format('%L','CUST_ANNA')]  ELSE ARRAY[]::text[] END
      , ',')
    );
  END IF;

  ----------------------------------------------------------------
  -- Авто (БАЗОВАЯ ТАБЛИЦА: ref.vehicle)
  ----------------------------------------------------------------
  SELECT vehicleid INTO veh_john FROM ref.vehicle WHERE vin='VIN-JSM-001' LIMIT 1;
  IF veh_john IS NULL THEN
    veh_john := gen_random_uuid();
    EXECUTE format(
      'INSERT INTO ref.vehicle(%s) VALUES (%s)',
      array_to_string(ARRAY['vehicleid','vin','plateno','make','model','year','customerid']
        || CASE WHEN veh_has_isactive THEN ARRAY['isactive'] ELSE ARRAY[]::text[] END
      , ','),
      array_to_string(ARRAY[
        format('%L::uuid', veh_john::text),
        format('%L','VIN-JSM-001'),
        format('%L','ABC-123'),
        format('%L','Toyota'),
        format('%L','Corolla'),
        '2012',
        format('%L::uuid', cust_john::text)
      ] 
        || CASE WHEN veh_has_isactive THEN ARRAY['TRUE'] ELSE ARRAY[]::text[] END
      , ',')
    );
  ELSE
    UPDATE ref.vehicle SET customerid=cust_john WHERE vehicleid=veh_john AND customerid IS DISTINCT FROM cust_john;
  END IF;

  SELECT vehicleid INTO veh_anna FROM ref.vehicle WHERE vin='VIN-ANP-001' LIMIT 1;
  IF veh_anna IS NULL THEN
    veh_anna := gen_random_uuid();
    EXECUTE format(
      'INSERT INTO ref.vehicle(%s) VALUES (%s)',
      array_to_string(ARRAY['vehicleid','vin','plateno','make','model','year','customerid']
        || CASE WHEN veh_has_isactive THEN ARRAY['isactive'] ELSE ARRAY[]::text[] END
      , ','),
      array_to_string(ARRAY[
        format('%L::uuid', veh_anna::text),
        format('%L','VIN-ANP-001'),
        format('%L','XYZ-777'),
        format('%L','VW'),
        format('%L','Golf'),
        '2016',
        format('%L::uuid', cust_anna::text)
      ] 
        || CASE WHEN veh_has_isactive THEN ARRAY['TRUE'] ELSE ARRAY[]::text[] END
      , ',')
    );
  ELSE
    UPDATE ref.vehicle SET customerid=cust_anna WHERE vehicleid=veh_anna AND customerid IS DISTINCT FROM cust_anna;
  END IF;

  ----------------------------------------------------------------
  -- Наряды (БАЗОВАЯ ТАБЛИЦА: doc.workorder)
  -- Без привязки к DocNo: опираемся на notes + vehicleid
  ----------------------------------------------------------------
  SELECT woid INTO wo1 FROM doc.workorder WHERE vehicleid=veh_john AND notes ILIKE 'Oil change %' LIMIT 1;
  IF wo1 IS NULL THEN
    wo1 := gen_random_uuid();
    INSERT INTO doc.workorder(woid, customerid, vehicleid, status, notes)
    VALUES (wo1, cust_john, veh_john, 'InProgress', 'Oil change + filter');
  END IF;

  SELECT woid INTO wo2 FROM doc.workorder WHERE vehicleid=veh_anna AND notes ILIKE 'Brake inspection %' LIMIT 1;
  IF wo2 IS NULL THEN
    wo2 := gen_random_uuid();
    INSERT INTO doc.workorder(woid, customerid, vehicleid, status, notes)
    VALUES (wo2, cust_anna, veh_anna, 'InProgress', 'Brake inspection + front pads');
  END IF;

  ----------------------------------------------------------------
  -- Строки работ/запчастей (БАЗОВЫЕ ТАБЛИЦЫ: doc.wolabor / doc.wopart)
  ----------------------------------------------------------------
  -- WO1: труд SRV_OIL
  SELECT ref.price_get(ids.s_oil::uuid,'Service',current_date) INTO v_price;
  IF NOT EXISTS (SELECT 1 FROM doc.wolabor WHERE woid=wo1 AND serviceid=ids.s_oil) THEN
    INSERT INTO doc.wolabor(wolaborid, woid, serviceid, hours, unitprice)
    VALUES (gen_random_uuid(), wo1, ids.s_oil, 1.0, COALESCE(v_price,1500.00));
  END IF;

  -- WO1: масло + фильтр
  IF NOT EXISTS (SELECT 1 FROM doc.wopart WHERE woid=wo1 AND partid=ids.p_oil) THEN
    INSERT INTO doc.wopart(wopartid, woid, warehouseid, partid, qtyused, priceperunit)
    VALUES (gen_random_uuid(), wo1, ids.wh_main, ids.p_oil, 1.0,
      (SELECT "Price" FROM ref."PriceList" WHERE "ItemType"='Part' AND "PartID"=ids.p_oil AND "ValidFrom"<=current_date
       ORDER BY "ValidFrom" DESC LIMIT 1));
  END IF;

  IF NOT EXISTS (SELECT 1 FROM doc.wopart WHERE woid=wo1 AND partid=ids.p_filter) THEN
    INSERT INTO doc.wopart(wopartid, woid, warehouseid, partid, qtyused, priceperunit)
    VALUES (gen_random_uuid(), wo1, ids.wh_main, ids.p_filter, 1.0,
      (SELECT "Price" FROM ref."PriceList" WHERE "ItemType"='Part' AND "PartID"=ids.p_filter AND "ValidFrom"<=current_date
       ORDER BY "ValidFrom" DESC LIMIT 1));
  END IF;

  -- WO2: труд SRV_BRK
  SELECT ref.price_get(ids.s_brk::uuid,'Service',current_date) INTO v_price;
  IF NOT EXISTS (SELECT 1 FROM doc.wolabor WHERE woid=wo2 AND serviceid=ids.s_brk) THEN
    INSERT INTO doc.wolabor(wolaborid, woid, serviceid, hours, unitprice)
    VALUES (gen_random_uuid(), wo2, ids.s_brk, 1.5, COALESCE(v_price,1800.00));
  END IF;

  -- WO2: передние колодки
  IF NOT EXISTS (SELECT 1 FROM doc.wopart WHERE woid=wo2 AND partid=ids.p_padfr) THEN
    INSERT INTO doc.wopart(wopartid, woid, warehouseid, partid, qtyused, priceperunit)
    VALUES (gen_random_uuid(), wo2, ids.wh_main, ids.p_padfr, 1.0,
      (SELECT "Price" FROM ref."PriceList" WHERE "ItemType"='Part' AND "PartID"=ids.p_padfr AND "ValidFrom"<=current_date
       ORDER BY "ValidFrom" DESC LIMIT 1));
  END IF;
END$$;

COMMIT;
