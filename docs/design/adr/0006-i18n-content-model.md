# ADR-0006: Language-agnostic content model

- **Status:** Proposed (pending review)
- **Date:** 2026-12-02
- **Deciders:** Kirill

## Context
Swedish and English now; more languages (e.g. Arabic, Ukrainian) later; legal text accuracy matters.

## Decision
Content stores text as `{lang: string}` maps; **IDs and logic are language-free**. Swedish is the authoritative language for legal terminology; other languages are translations with a `reviewed` flag. Layout supports RTL. Scene graphics avoid embedded text.

## Consequences
+ Adding a language = adding strings + review, no schema change.
- Translation QA of rules is real work; parity validator needed (numbers, negations).

## Alternatives considered
Separate content per language (duplicates, drift); runtime machine translation (unverifiable legal text).
