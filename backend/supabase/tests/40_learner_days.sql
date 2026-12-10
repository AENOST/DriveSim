-- v3 learner documents: the `days` map behind the streak and the daily goal.
\set VERBOSITY terse

insert into auth.users (id, email) values ('77777777-7777-7777-7777-777777777777', 'days@example.test');

do $$
declare base jsonb := '{"thetas":{},"attempts":{},"srs":{},"last":{},"seen":[],"answered":1}'::jsonb;
begin
  perform set_config('request.jwt.claims', '{"sub":"77777777-7777-7777-7777-777777777777","role":"authenticated"}', true);
  set local role authenticated;

  perform public.put_learner(base || '{"v":3,"days":{"2026-12-04":7,"2026-11-30":1}}'::jsonb, 0);
  perform test.ok((select state -> 'days' ->> '2026-12-04' from public.learner_state where user_id = auth.uid()) = '7',
                  'a v3 document with days is stored');

  perform test.ok(public.put_learner(base || '{"v":2}'::jsonb, 1) = 2,
                  'a v2 document from a tab that has not reloaded is still accepted');
  perform public.put_learner(base || '{"v":3,"days":{"2026-12-04":7}}'::jsonb, 2);
end $$;

-- rubbish in `days` is refused, so a broken or hostile client cannot grow the row or poison the streak
do $$
declare base jsonb := '{"v":3,"thetas":{},"attempts":{},"srs":{},"last":{},"seen":[],"answered":1}'::jsonb;
        bad jsonb[] := array[
          '{"days":[]}'::jsonb,                          -- not an object
          '{"days":{"4 december":3}}'::jsonb,            -- not a date key
          '{"days":{"2026-12-04":"3"}}'::jsonb,          -- not a number
          '{"days":{"2026-12-04":0}}'::jsonb,            -- zero is not an answer
          '{"days":{"2026-12-04":-2}}'::jsonb,           -- negative
          '{"days":{"2026-12-04":1.5}}'::jsonb,          -- not whole
          '{"days":{"2026-12-04":100001}}'::jsonb,       -- absurd
          '{"v":5}'::jsonb,                              -- unknown version (v4 is valid as of 20261210000001)
          '{"weeks":{}}'::jsonb                          -- unknown key
        ];
        b jsonb; rev int;
begin
  perform set_config('request.jwt.claims', '{"sub":"77777777-7777-7777-7777-777777777777","role":"authenticated"}', true);
  set local role authenticated;
  select l.rev into rev from public.learner_state l where user_id = auth.uid();
  foreach b in array bad loop
    begin
      perform public.put_learner(base || b, rev);
      raise exception 'FAIL: the database accepted %', b::text;
    exception when sqlstate '22023' then
      raise notice 'ok - rejects %', b::text;
    end;
  end loop;
  perform test.ok((select l.rev from public.learner_state l where user_id = auth.uid()) = rev, 'no rejected document was stored');
end $$;

-- a document at the cap is fine, one past it is not
do $$
declare base jsonb := '{"v":3,"thetas":{},"attempts":{},"srs":{},"last":{},"seen":[],"answered":1}'::jsonb;
        many jsonb; rev int;
begin
  perform set_config('request.jwt.claims', '{"sub":"77777777-7777-7777-7777-777777777777","role":"authenticated"}', true);
  set local role authenticated;
  select l.rev into rev from public.learner_state l where user_id = auth.uid();
  select jsonb_object_agg(to_char(date '2020-01-01' + i, 'YYYY-MM-DD'), 1) into many from generate_series(0, 399) i;
  perform public.put_learner(base || jsonb_build_object('days', many), rev);
  perform test.ok(true, '400 days is accepted');
  select jsonb_object_agg(to_char(date '2020-01-01' + i, 'YYYY-MM-DD'), 1) into many from generate_series(0, 400) i;
  perform test.denied(format('select public.put_learner(%L::jsonb, %s)', base || jsonb_build_object('days', many), rev + 1),
                      '22023', '401 days is refused');
end $$;

\echo 'All learner-days tests passed.'
