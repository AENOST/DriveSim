-- Display-name rules, reached the way an attacker would reach them: as `authenticated`, straight at the table,
-- with no browser involved. Mirrors packages/core/src/profile.js.
\set VERBOSITY terse
-- NOTE: this cluster may run under the C locale, where 'Å' is not [[:alpha:]]. That is deliberate - it is why
-- private.valid_display_name() avoids character classes. Do not "fix" these cases by reintroducing them.

insert into auth.users (id, email) values
  ('55555555-5555-5555-5555-555555555555', 'name@example.test'),
  ('66666666-6666-6666-6666-666666666666', 'other@example.test');

-- ---------------------------------------------------------------- accepted
do $$
declare good text[] := array['Kirill', 'Åsa', 'Nina O''Brien', 'Jean-Luc', 'Ali 7', 'Нина', 'J.R. Tolkien', 'Ødegård'];
        n text;
begin
  perform set_config('request.jwt.claims', '{"sub":"55555555-5555-5555-5555-555555555555","role":"authenticated"}', true);
  set local role authenticated;
  foreach n in array good loop
    update public.profile set display_name = n where user_id = auth.uid();
    perform test.ok((select display_name from public.profile where user_id = auth.uid()) = n, 'accepts ' || n);
  end loop;
  update public.profile set display_name = null where user_id = auth.uid();
  perform test.ok((select display_name is null from public.profile where user_id = auth.uid()), 'a name is optional');
end $$;

-- ---------------------------------------------------------------- rejected by the database, not by the client
do $$
declare bad text[] := array[
          'K', repeat('a', 31),                                       -- length
          ' Kirill', 'Kirill ', 'Kirill  K', E'Kirill\tK',            -- spacing
          'Admin', 'ADMIN', 'a d m i n', '-admin-', 'Trafikverket', 'DriveSim',   -- impersonation
          '123', '...',                                               -- no letter
          'www.example.com.se',                                       -- domain-ish (three dots)
          'me@example.com', 'http://x.se', '<script>x</script>',      -- not in the character set
          'Kirill' || E'‮' || 'X',                               -- bidi override
          'Kir' || E'​' || 'ill',                                -- zero-width space
          'Kirill' || E'­',                                      -- soft hyphen
          'Kirill' || E'\u0007'                                       -- control character
        ];
        n text;
begin
  perform set_config('request.jwt.claims', '{"sub":"55555555-5555-5555-5555-555555555555","role":"authenticated"}', true);
  set local role authenticated;
  foreach n in array bad loop
    begin
      update public.profile set display_name = n where user_id = auth.uid();
      raise exception 'FAIL: the database accepted %', quote_literal(n);
    exception when check_violation then
      raise notice 'ok - rejects %', quote_literal(n);
    end;
  end loop;
  perform test.ok((select display_name is null from public.profile where user_id = auth.uid()), 'no rejected name was stored');
end $$;

-- ---------------------------------------------------------------- the name does not widen what a user may touch
do $$
begin
  perform set_config('request.jwt.claims', '{"sub":"55555555-5555-5555-5555-555555555555","role":"authenticated"}', true);
  set local role authenticated;
  update public.profile set display_name = 'Kirill' where user_id = '66666666-6666-6666-6666-666666666666';
  perform test.ok(not found, 'a user cannot rename somebody else');
  perform test.denied($q$update public.profile set user_id = '66666666-6666-6666-6666-666666666666' where user_id = auth.uid()$q$,
                      '42501', 'a user cannot move their profile onto another account');
  perform test.ok(test.count($q$select 1 from pg_proc p join pg_namespace n on n.oid = p.pronamespace
                               where p.proname = 'valid_display_name' and n.nspname = 'public'$q$) = 0,
                  'the rule function is not in the API-exposed schema');
  perform test.ok(has_function_privilege('authenticated', 'private.valid_display_name(text)', 'execute'),
                  'but the check constraint can still call it');
end $$;

-- deleting the account takes the name with it
do $$
begin
  set local role postgres;
  perform set_config('request.jwt.claims', '', true);
  delete from auth.users where id = '55555555-5555-5555-5555-555555555555';
  perform test.ok(test.count($q$select 1 from public.profile where user_id = '55555555-5555-5555-5555-555555555555'$q$) = 0,
                  'deleting the account erases the display name');
end $$;

\echo 'All display-name tests passed.'
