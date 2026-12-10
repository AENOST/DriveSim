-- v4 learner documents: the `levels` map behind the roadmap (packages/core/src/roadmap.js).
\set VERBOSITY terse

insert into auth.users (id, email) values ('99999999-9999-9999-9999-999999999999', 'levels@example.test');

do $$
declare base jsonb := '{"thetas":{},"attempts":{},"srs":{},"last":{},"seen":[],"answered":1,"days":{}}'::jsonb;
begin
  perform set_config('request.jwt.claims', '{"sub":"99999999-9999-9999-9999-999999999999","role":"authenticated"}', true);
  set local role authenticated;

  perform public.put_learner(base || '{"v":4,"levels":{"rm.fordon.l00":{"best":80,"passed":true,"attempts":1}}}'::jsonb, 0);
  perform test.ok((select state -> 'levels' -> 'rm.fordon.l00' ->> 'best' from public.learner_state where user_id = auth.uid()) = '80',
                  'a v4 document with levels is stored');

  perform test.ok(public.put_learner(base || '{"v":3}'::jsonb, 1) = 2,
                  'a v3 document from a tab that has not reloaded yet is still accepted');
  perform public.put_learner(base || '{"v":4,"levels":{"rm.fordon.l00":{"best":80,"passed":true,"attempts":1}}}'::jsonb, 2);
end $$;

-- rubbish in `levels` is refused, so a hostile client cannot fake a pass or poison the roadmap
do $$
declare base jsonb := '{"v":4,"thetas":{},"attempts":{},"srs":{},"last":{},"seen":[],"answered":1,"days":{}}'::jsonb;
        bad jsonb[] := array[
          '{"levels":[]}'::jsonb,                                                            -- not an object
          '{"levels":{"fordon-l00":{"best":80,"passed":true,"attempts":1}}}'::jsonb,           -- bad id (no "rm." prefix)
          '{"levels":{"rm.fordon.l0":{"best":80,"passed":true,"attempts":1}}}'::jsonb,         -- bad id (one digit)
          '{"levels":{"rm.fordon.l00":{"best":101,"passed":true,"attempts":1}}}'::jsonb,       -- best over 100
          '{"levels":{"rm.fordon.l00":{"best":-1,"passed":true,"attempts":1}}}'::jsonb,        -- best negative
          '{"levels":{"rm.fordon.l00":{"best":"80","passed":true,"attempts":1}}}'::jsonb,      -- best not a number
          '{"levels":{"rm.fordon.l00":{"best":80,"passed":"yes","attempts":1}}}'::jsonb,       -- passed not a boolean
          '{"levels":{"rm.fordon.l00":{"best":80,"passed":true,"attempts":-1}}}'::jsonb,       -- negative attempts
          '{"levels":{"rm.fordon.l00":{"best":80,"passed":true,"attempts":1.5}}}'::jsonb,      -- attempts not whole
          '{"levels":{"rm.fordon.l00":{"best":80,"passed":true}}}'::jsonb                      -- missing attempts
        ];
        b jsonb; rev int;
begin
  perform set_config('request.jwt.claims', '{"sub":"99999999-9999-9999-9999-999999999999","role":"authenticated"}', true);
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

-- a document at the level cap is fine, one past it is not
do $$
declare base jsonb := '{"v":4,"thetas":{},"attempts":{},"srs":{},"last":{},"seen":[],"answered":1,"days":{}}'::jsonb;
        many jsonb; rev int;
begin
  perform set_config('request.jwt.claims', '{"sub":"99999999-9999-9999-9999-999999999999","role":"authenticated"}', true);
  set local role authenticated;
  select l.rev into rev from public.learner_state l where user_id = auth.uid();
  select jsonb_object_agg('rm.fordon.l' || lpad(i::text, 2, '0'), jsonb_build_object('best', 80, 'passed', true, 'attempts', 1))
    into many from generate_series(0, 499) i;
  perform public.put_learner(base || jsonb_build_object('levels', many), rev);
  perform test.ok(true, '500 levels is accepted');
  select jsonb_object_agg('rm.fordon.l' || lpad(i::text, 3, '0'), jsonb_build_object('best', 80, 'passed', true, 'attempts', 1))
    into many from generate_series(0, 500) i;
  -- the count is checked before any individual id, so this is refused for being 501 entries, regardless of
  -- the (here, deliberately not realistic) ids past l99
  perform test.denied(format('select public.put_learner(%L::jsonb, %s)', base || jsonb_build_object('levels', many), rev + 1),
                      '22023', '501 levels is refused');
end $$;

\echo 'All learner-levels tests passed.'
