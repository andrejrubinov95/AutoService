BEGIN;
DO $$
BEGIN
  IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname='u_maria') THEN
    CREATE ROLE u_maria LOGIN PASSWORD 'maria' INHERIT;
  END IF;
  IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname='u_igor') THEN
    CREATE ROLE u_igor  LOGIN PASSWORD 'igor'  INHERIT;
  END IF;
END$$;

GRANT role_service, role_ar  TO u_maria;
GRANT role_store,  role_ap   TO u_igor;
GRANT role_read              TO u_maria, u_igor;
COMMIT;
