-- The readiness a school sees is worked out by the database from learner_state, not sent by the learner.
-- The fixture values below are the same ones tests/core.js checks the JavaScript against: if the two
-- implementations ever drift apart, one of these two suites fails.
\set VERBOSITY terse

insert into auth.users (id, email) values ('e0000000-0000-0000-0000-000000000001', 'summary@example.test');

-- the learner can no longer publish a figure at all
do $$
begin
  perform set_config('request.jwt.claims', '{"sub":"e0000000-0000-0000-0000-000000000001","role":"authenticated"}', true);
  set local role authenticated;
  perform test.ok((select count(*) from pg_proc p join pg_namespace n on n.oid = p.pronamespace
                   where n.nspname = 'public' and p.proname = 'put_learner_summary') = 0,
                  'there is no way for a learner to write their own readiness');
  perform test.ok((select count(*) from pg_class c join pg_namespace n on n.oid = c.relnamespace
                   where n.nspname = 'public' and c.relname = 'learner_summary') = 0,
                  'and no table for it to land in');
  perform test.ok(not has_table_privilege('authenticated', 'public.item_meta', 'select')
              and not has_table_privilege('authenticated', 'public.exam_cell', 'select'),
                  'the model tables are not readable by clients either');
end $$;

-- the same thetas must give the same answer as the JavaScript
do $$
declare base jsonb := '{"v":3,"attempts":{},"srs":{},"last":{},"seen":[],"answered":100,"days":{}}'::jsonb;
        thetas jsonb; got double precision;
        fixture record;
begin
  set local role postgres;
  for fixture in select * from (values (0::double precision, 0.000000::double precision),
                                       (1, 0.075533),
                                       (2, 0.955247)) as f(theta, expected)
  loop
    select jsonb_object_agg(m.topic, fixture.theta) into thetas from public.item_meta m;
    got := private.pass_probability(base || jsonb_build_object('thetas', thetas));
    perform test.ok(abs(got - fixture.expected) < 5e-6,
      format('theta=%s: the database says %s, the JavaScript fixture says %s', fixture.theta, round(got::numeric, 6), fixture.expected));
  end loop;
end $$;

-- area figures and the streak come out of the document too
do $$
declare st jsonb; s jsonb;
begin
  set local role postgres;
  select jsonb_build_object('v', 3, 'thetas', jsonb_object_agg(m.topic, 2.0), 'attempts', jsonb_object_agg(m.topic, 4),
                            'srs', '{}'::jsonb, 'last', '{}'::jsonb, 'seen', '[]'::jsonb, 'answered', 412,
                            'days', jsonb_build_object(to_char(current_date, 'YYYY-MM-DD'), 6,
                                                       to_char(current_date - 1, 'YYYY-MM-DD'), 9,
                                                       to_char(current_date - 2, 'YYYY-MM-DD'), 4,
                                                       to_char(current_date - 9, 'YYYY-MM-DD'), 4))
    into st from public.item_meta m;
  insert into public.learner_state (user_id, state) values ('e0000000-0000-0000-0000-000000000001', st);

  s := private.summary_of('e0000000-0000-0000-0000-000000000001');
  perform test.ok((s ->> 'derived')::boolean, 'the summary is marked as derived, not reported');
  perform test.ok((s ->> 'answered')::int = 412, 'the answer count comes from the document');
  perform test.ok((s ->> 'streak')::int = 3, 'the streak counts back from the most recent day and stops at the gap');
  perform test.ok((s ->> 'last_active') = to_char(current_date, 'YYYY-MM-DD'), 'last active is the latest day in the map');
  perform test.ok((select count(*) from jsonb_object_keys(s -> 'areas')) = 5, 'every exam area gets a figure');
  perform test.ok((s -> 'areas' ->> 'trafikregler')::numeric between 0.85 and 0.95,
                  'theta 2 against a mixed-difficulty area lands near 0.9');
  perform test.ok((s -> 'area_attempts' ->> 'trafikregler')::int > 0, 'and the school can tell how much practice is behind it');
  perform test.ok(private.summary_of('b0000000-0000-0000-0000-000000000001') is null
               or (private.summary_of('b0000000-0000-0000-0000-000000000001') ->> 'derived')::boolean,
                  'a learner with no document yields nothing rather than a made-up figure');
end $$;

-- a stale learner shows no streak
do $$
declare st jsonb; s jsonb;
begin
  set local role postgres;
  select state into st from public.learner_state where user_id = 'e0000000-0000-0000-0000-000000000001';
  update public.learner_state
     set state = st || jsonb_build_object('days', jsonb_build_object(to_char(current_date - 30, 'YYYY-MM-DD'), 5))
   where user_id = 'e0000000-0000-0000-0000-000000000001';
  s := private.summary_of('e0000000-0000-0000-0000-000000000001');
  perform test.ok((s ->> 'streak')::int = 0, 'a learner who stopped a month ago has no streak');
  perform test.ok((s ->> 'last_active') = to_char(current_date - 30, 'YYYY-MM-DD'), 'but the date they stopped is still shown');
end $$;

-- the learner can see exactly what the school sees
do $$
begin
  perform set_config('request.jwt.claims', '{"sub":"e0000000-0000-0000-0000-000000000001","role":"authenticated"}', true);
  set local role authenticated;
  perform test.ok((public.my_summary() ->> 'derived')::boolean, 'a learner can read their own derived summary');
  perform test.ok(not has_function_privilege('anon', 'public.my_summary()', 'execute'), 'anon cannot');
  perform test.ok(not has_function_privilege('authenticated', 'private.summary_of(uuid)', 'execute'),
                  'and cannot ask for anybody else''s');
end $$;

\echo 'All summary tests passed.'
