# Language handoff for every lesson

Use these 23 targets for all 64 briefs. This list comes from the earlier DriveSim language project. The codes below are proposed working keys until checked against the actual v3.2 manifest. Preserve published IDs and record explicit aliases for any differences.

| Key | Language | Direction |
|---|---|---|
| sv | Swedish | LTR |
| en | British English | LTR |
| uk | Ukrainian | LTR |
| pl | Polish | LTR |
| ar | Modern Standard Arabic | RTL |
| sq | Albanian | LTR |
| bs | Bosnian | LTR |
| hr | Croatian | LTR |
| sr | Serbian (Cyrillic) | LTR |
| fi | Finnish | LTR |
| fr | French | LTR |
| fa | Persian (Farsi) | RTL |
| ru | Russian | LTR |
| so | Somali | LTR |
| ckb | Central Kurdish (Sorani) | RTL |
| es | Spanish | LTR |
| es-CO | Colombian Spanish | LTR |
| th | Thai | LTR |
| ti | Tigrinya | LTR |
| tr | Turkish | LTR |
| de | German | LTR |
| prs | Dari | RTL |
| hi | Hindi | LTR |

## Reconcile before reusing text

The earlier project reported 2,982 text entries per locale in v3, including 314 questions. It flagged 94 entries for numeric review. These are historical reports. No archive or independent verification accompanies this document. The new lessons require their own coverage checks.

1. Locate v3.2 and its manifest in supplied materials. If unavailable, record the missing archive, proceed with new drafts and defer reconciliation. Never claim an import or overwrite prior translations. Keep separate variants for Colombia, Dari and each of Bosnian, Croatian and Serbian.
2. Compare stable keys and Swedish source revisions against current main. Preserve reviewed matches. Flag changed or ambiguous sources for fresh review. Track missing, stale, draft and speaker-reviewed counts separately for each locale. Resolve the numeric findings against the actual files and recheck all values, units, decimal separators, exceptions and negations.
3. For each lesson maintain a Swedish key list in drafts/<id>/locales/sv.json. Use flat, stable keys such as intro.goal, scene.prediction, question.<id>.option.a and question.<id>.feedback.a. Supply matching <locale>.json files for the other 22 targets. Include titles, explanations, options, feedback, retries, delayed recall, diagram alternatives and spoken scripts. Keep scoring keys and legal facts shared. Derive sv/en bank fields from the same copy. Keep the 21 additional locales in draft files outside the bank until validation supports them.
4. Compare key sets and placeholders exactly, reject empty values and flag copied fallback text. Have a fluent reviewer solve each translated item and check Swedish rule meaning before release. Test Arabic, Persian, Sorani and Dari with mixed numerals and sign IDs. Preserve road geometry, lane direction and the meaning of left and right.
5. Track audio separately. The earlier Piper package reported 279 clips in each of 15 variants. The separate speed-adaptation pack reported title and rule clips for all 23 under sc.trafiksakerhet.anpassa-farten. Verify manifests, voice licences, pronunciation and Unity references before reuse. Do not infer full narration from one scenario.

The site at 9a0715a enables Swedish and English. Ukrainian and Arabic are planned. Follow docs/adding-a-language.md for integration and extend completeness tests to the lesson files. Never enable a language merely because the files exist.
