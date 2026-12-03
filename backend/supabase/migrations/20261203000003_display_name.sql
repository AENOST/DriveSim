-- Display names ("what do you want to be called"), roadmap 1.5 follow-up.
--
-- The client validates in packages/core/src/profile.js, but that is convenience only: `authenticated` holds
-- UPDATE (display_name) on public.profile, so anyone with a token can PATCH PostgREST directly and never run
-- the browser code. This constraint is the one that actually holds.
--
-- Locale independence: `[[:alpha:]]` and `[[:punct:]]` follow the database's lc_ctype, which is en_US.UTF-8 on
-- Supabase but C on a plain local cluster - under C, "Åsa" is not alphabetic and would be refused. So nothing
-- below depends on a character class: the dangerous sets are written out as explicit code points. The client
-- additionally narrows the alphabet to Unicode letters/marks/digits (\p{L}\p{M}\p{N}), which SQL cannot express
-- portably; the difference only lets through odd-but-harmless names (an emoji), never an unsafe one.

create schema if not exists private;
revoke all on schema private from public;
grant usage on schema private to authenticated, service_role;

create function private.valid_display_name(name text) returns boolean
language plpgsql immutable strict as $$
declare
  letters text;
  reserved constant text[] := array[
    'admin', 'admins', 'administrator', 'administratör', 'moderator', 'mod', 'support',
    'drivesim', 'system', 'systemet', 'root', 'null', 'undefined', 'anonymous', 'anonym',
    'trafikverket', 'transportstyrelsen', 'polisen', 'polis', 'trafikskola'];
begin
  -- Normalised the same way the client normalises: no leading/trailing space, no runs of whitespace,
  -- so two names cannot differ only by invisible spacing.
  if name <> btrim(name) or name ~ '\s\s' or name ~ '[\n\r\t]' then return false; end if;

  -- Hidden and spoofing characters: C0/C1 controls, zero-width, bidi overrides, blank-rendering code points.
  -- Two names must never render identically, and no name may reorder the text printed around it.
  if name ~ ('[' || E'\u0001-\u001F\u007F-\u009F­͏᠎​-‏⁠⁦-⁩‪-‮⠀﻿' || ']') then return false; end if;

  if char_length(name) < 2 or char_length(name) > 30 then return false; end if;

  -- Every ASCII punctuation mark except apostrophe, period and hyphen. This is what keeps e-mail addresses
  -- (@), URLs (: /) and markup (< >) out, without asking the database what a letter is.
  if name ~ ('[' || E'!"#$%&()*+,/:;<=>?@\\[\\\\\\]^_`{|}~' || ']') then return false; end if;

  -- At least one character that is not a digit, space or separator: a name must say something.
  letters := regexp_replace(name, '[0-9 ''’.-]', '', 'g');
  if letters = '' then return false; end if;

  if (char_length(name) - char_length(replace(name, '.', ''))) > 2 then return false; end if;

  -- Impersonating the app, an authority or a staff member. Compared on the letters alone, so "a d m i n",
  -- "-ADMIN-" and "Admin7" are caught while ordinary names that merely contain the letters are not.
  if lower(letters) = any (reserved) then return false; end if;

  return true;
end $$;

comment on function private.valid_display_name(text) is
  'Server-side display-name rules. Mirrors packages/core/src/profile.js; the client check is convenience, this is the one that holds. In `private` so PostgREST does not expose it as an RPC endpoint.';

alter table public.profile
  add constraint profile_display_name_valid
  check (display_name is null or private.valid_display_name(display_name));

revoke all on function private.valid_display_name(text) from public;
-- A CHECK constraint runs as the calling role, so the client role must be able to execute it.
grant execute on function private.valid_display_name(text) to authenticated, service_role;
