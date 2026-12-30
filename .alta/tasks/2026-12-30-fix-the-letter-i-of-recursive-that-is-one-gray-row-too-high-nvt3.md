---
title: "Fix the letter I of Recursive that is one gray row too high at small sizes"
kind: problem
status: pending
created: 2026-12-30
summary: "At scale 1 the capital I of Recursive has an extra gray row at its top, and its neighbours have none. So engraved labels look as if the I had a dot."
---

## Why

Seen in XenoAtom.UI while the gallery was built. `DENSITY OF TITLES` drawn with Recursive at scale 1:

- mono, 10.5 units, weight 500: the `I` has a gray row above the top of `S` and `T`
- text voice, 13 units, weight 400: the same
- mono at 11 and 12 units: right

At scale 6 all letters have the same height, so the outline is right, and something fits this glyph to the pixels in another way than its neighbours.

## What to do

Find out whether it comes from the instructions in the font or from the code that fits glyphs to pixels, and give all capitals the same top. A test can compare the first row with ink of `I` and `T`.

## Where

The text part of XenoAtom.Drawing. I have not found the place. To see it: a `TextBlock` with `TextKind.Overline` in a `TestApplication` of XenoAtom.UI with `Scale = 1`, enlarged six times.
