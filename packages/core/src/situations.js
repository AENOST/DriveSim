'use strict';
/**
 * From a theory question to a situation you can try (Kirill, 2026-12-14: "a user answers a difficult theory
 * question incorrectly ... they can immediately ... experience that exact traffic situation").
 *
 * A question names the rule facts it tests (item.fact_ids); a junction scenario names the facts it shows
 * (scenario.facts). A scenario is offered only when the two share a fact - never by topic or by guess, so a
 * question about tyres is never answered with a junction. Most questions have no matching situation; that is
 * the honest answer, and then nothing is offered.
 *
 * Order: most facts in common first, then the scenarios' own order, so the same question always offers the same
 * situations.
 */
function match(factIds, scenarios, limit) {
  const want = new Set(factIds || []);
  if (!want.size) return [];
  const hits = [];
  (scenarios || []).forEach((s, i) => {
    const shared = (s.facts || []).filter(f => want.has(f)).length;
    if (shared) hits.push({ s, shared, i });
  });
  hits.sort((a, b) => b.shared - a.shared || a.i - b.i);
  return hits.slice(0, limit == null ? 2 : limit).map(h => h.s);
}

module.exports = { match };
