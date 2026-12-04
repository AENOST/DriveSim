-- private.valid_display_name() was written without a pinned search_path. It is security INVOKER, so the test
-- that checks every security-definer function missed it - but it runs inside a CHECK constraint, which makes
-- it worth pinning anyway: if a caller could ever put a schema of their own ahead of pg_catalog, the btrim and
-- regexp calls inside it would be theirs. Everything the function uses lives in pg_catalog, which is searched
-- regardless, so an empty search_path changes nothing except who else could get in.
alter function private.valid_display_name(text) set search_path = '';
