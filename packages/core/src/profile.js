'use strict';
/* Display name ("what do you want to be called"). Rules live here so the web client, the tests and the SQL
 * constraint in backend/supabase/migrations/20261203000003_display_name.sql all say the same thing.
 *
 * The client check is CONVENIENCE, not security: anyone can POST straight to PostgREST with their own token
 * and skip it. The database constraint is what actually holds, and it is tested in backend/supabase/tests. */

const MIN = 2, MAX = 30, MAX_DOTS = 2;

/* Characters that must never reach storage, whatever they look like on screen:
 *   C0/C1 control, DEL                        – terminal and log injection
 *   U+200B-200F, U+2060, U+FEFF               – zero-width: two "different" names that render identically
 *   U+202A-202E, U+2066-2069                  – bidi overrides: text that displays right-to-left and can fake a name
 *   U+00AD soft hyphen, U+180E, U+2800        – invisible or blank-rendering
 *   U+034F combining grapheme joiner          – invisible
 * This is about impersonation and spoofing. XSS is handled where it belongs: escaping on output. */
const HIDDEN_RE = /[\u0000-\u001F\u007F-\u009F­͏᠎​-‏⁠⁦-⁩‪-‮⠀﻿]/u;

/** Letters (any script, so Åsa, Ødegård, Нина and عمر all work), digits, space, hyphen, apostrophe, period. */
const ALLOWED_RE = /^[\p{L}\p{M}\p{N} '’.\-]+$/u;
const LETTER_RE = /\p{L}/u;

/* Names that would let someone pose as the app, an authority or a staff member. Whole-word match after
 * stripping anything that is not a letter, so "Admin", "a d m i n" and "-ADMIN-" are all caught, while
 * ordinary names that merely contain the letters (Adminah, Sune Modersson) are not. */
const RESERVED = [
  'admin', 'admins', 'administrator', 'administratör', 'administrator', 'moderator', 'mod', 'support',
  'drivesim', 'system', 'systemet', 'root', 'null', 'undefined', 'anonymous', 'anonym',
  'trafikverket', 'transportstyrelsen', 'polisen', 'polis', 'trafikskola'
];

/* Real whitespace only. Deliberately NOT /\s/, which in JavaScript also matches U+FEFF: collapsing that into a
 * space would quietly turn an invisible character into a valid name instead of refusing it. */
const SPACE_RE = /[ \t\n\r\f\v\u00a0\u1680\u2000-\u200a\u2028\u2029\u202f\u205f\u3000]+/gu;

/** Trim and collapse runs of whitespace, so " Kirill   K " and "Kirill K" cannot both exist. */
function normalizeDisplayName(raw) {
  return String(raw === undefined || raw === null ? '' : raw).replace(SPACE_RE, ' ').trim();
}

/**
 * @param {string} raw
 * @returns {{ok: true, value: string} | {ok: false, error: string}}
 *   error: empty | too_short | too_long | hidden | charset | no_letter | dots | reserved
 */
function validateDisplayName(raw) {
  if (typeof raw !== 'string') return { ok: false, error: 'empty' };   // never coerce: ['Kirill'] is a caller bug
  const value = normalizeDisplayName(raw);
  const len = Array.from(value).length;                        // code points, so emoji-length names cannot sneak past
  if (len === 0) return { ok: false, error: 'empty' };
  if (HIDDEN_RE.test(value)) return { ok: false, error: 'hidden' };
  if (len < MIN) return { ok: false, error: 'too_short' };
  if (len > MAX) return { ok: false, error: 'too_long' };
  if (!ALLOWED_RE.test(value)) return { ok: false, error: 'charset' };
  if (!LETTER_RE.test(value)) return { ok: false, error: 'no_letter' };
  if ((value.match(/\./gu) || []).length > MAX_DOTS) return { ok: false, error: 'dots' };
  const letters = value.toLowerCase().replace(/[^\p{L}]/gu, '');
  if (RESERVED.indexOf(letters) !== -1) return { ok: false, error: 'reserved' };
  return { ok: true, value };
}

module.exports = { validateDisplayName, normalizeDisplayName, MIN, MAX, MAX_DOTS, RESERVED, HIDDEN_RE };
