# Settings navigation — the hooks

Structure only. The styling is unchanged on purpose: it is the visual agent's to redo, and this
document is what it can be redone against.

## Shape

Settings used to be one scrolling page of five cards. It is now a menu of sub-pages, one level deep.

```
app  →  [gear]  →  settings menu  →  one sub-page
                                  →  teacher view (its own screen)
```

The menu shows one row per section, each with a heading and a line saying what is behind it. Rows that
need an account (driving school, teacher view) are absent when signed out — not disabled, absent.

## Hooks

| Hook | Where | What it does |
|---|---|---|
| `#settingsBtn` | header | opens the menu |
| `.setmenu` | menu | the list container |
| `.setrow` | menu | one row; holds `.srtxt` (`b` heading + `small` description) and `.srgo` (the chevron) |
| `[data-setpage="account"]` | menu row | e-mail, sync, display name |
| `[data-setpage="school"]` | menu row | the learner's driving-school card. Signed in only |
| `[data-setpage="app"]` | menu row | theme and language, together |
| `[data-act="teacher"]` | menu row | jumps to the teacher view. Signed in only |
| `[data-act="back-menu"]` | sub-page bar | up to the menu |
| `[data-act="back-settings"]` | menu bar, teacher bar | out of settings |
| `#sethead` | every bar | the `h2`; `tabindex="-1"`, and focus lands here on every navigation |
| `.setbar` | every bar | back button + heading |

Everything inside a sub-page is unchanged: `.setcard`, `[data-acct*]`, `[data-school*]`, `[data-theme-set]`,
`.langopt` and the rest are where they were.

## Two things that are easy to break

**Back must go through history.** Every back button calls `history.back()` when one of our own entries is on
top, and the view is rendered by the `popstate` handler. A button that re-renders without moving the stack
leaves a history entry that appears to do nothing, and on Android the hardware back button then walks through
phantom steps. If you add a navigation control, give it a `data-act` and let `app.js` handle it; do not call
a render function from markup.

**Focus.** `#sethead` carries `tabindex="-1"` and is focused after every navigation. That is what tells a
screen-reader user the page changed. Keep the attribute and keep the element.

## Covered by

`tests/e2e/startpage.py`, section 3b: the menu renders as rows rather than a scroll, every row has a
description, a sub-page shows only its own section, the heading takes focus, the browser back gesture goes up
one level rather than out of settings, and the in-app back button does the same thing as the gesture.

The other suites navigate with two helpers, `setpage(pg, page)` and `leaveset(pg)`, so a later change to the
menu is one edit rather than sixteen.
