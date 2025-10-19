\set ON_ERROR_STOP on
BEGIN;

DO $$
DECLARE r RECORD;
BEGIN
  FOR r IN
    SELECT DISTINCT w.woid
    FROM doc.workorder w
    LEFT JOIN doc.wopart  wp ON wp.woid = w.woid
    LEFT JOIN doc.wolabor wl ON wl.woid = w.woid
    WHERE w.status IS DISTINCT FROM 'Done'
      AND (w.notes ILIKE 'Oil change %' OR w.notes ILIKE 'Brake inspection %')
  LOOP
    PERFORM doc.svc_conduct_workorder(r.woid);
  END LOOP;
END$$;

COMMIT;
