# Share image per template (Phase 6d): design

Date: 2026-11-30. Branch: `feature/phase-6d-og-per-template`, based on `feature/phase-6c-pdf-fonts-layouts` (PR #63, not merged yet).
Roadmap: `docs/templates-and-onboarding-plan.md`, "Phase 6: CV output per template". This closes the item 6c left open: "`/og.png` taking
the template's look". It needs 6c's bundled fonts (`PdfFonts`) and its archetype-preset pattern (`CvPdfStyle`), so it cannot start from `develop`.

## Goal

`/og.png` (the 1200×630 link-preview image) follows the saved template the way `/cv.pdf` already does: the template's accent colour and
one composition per layout archetype. A Healthcare site and a Software site no longer share one dark blue card.

## Today

- `OgImage.Generate(name, title, domainLabel, tagline)` draws one dark card (`#0B0F14`) with hard-coded text colours and a hard-coded
  blue (`#60A5FA`, `#93C5FD`). It reads nothing from the template. Fonts are `PdfFonts.Body` since 6c.
- `/og.png` in `Program.cs` reads the site profile only (name, role, URL, hero headline), under the "Generated" output cache policy.
- The accent for the CV is `TemplateView.CvAccent`: the owner's picked accent in its `light.strong` tone, else the template's
  `copy.cv.accent`, else `CvSections.DefaultAccent`. These are print tones for white paper (for example `#115e59`, `#15375c`), too dark
  for the current near-black card.
- Switching template or accent saves through `ProfileEditor.UpdateLatestAsync`, which evicts the "Generated" cache; `/cv.pdf` relies on this today.
- The only test of the image itself is `CvOutputTests` line 179 (a PNG is produced); route tests only check status and that bytes change when the hero changes.

## Design

### Style by archetype

- `OgStyle` is a small immutable record, resolved by `OgStyle.For(archetype)` (the way `CvPdfStyle.For` and layout partials are chosen: by
  archetype, never by template key). An unknown archetype gets the Showcase preset.
- Parameters: the card background, the name colour, the muted (role) colour, whether the card is dark, and the decoration (none, top bar,
  short rule under the name, left band). Type sizes are part of the preset.
- Presets:
  - **Showcase** (dark): today's layout, unchanged.
  - **Credentials** (light): a solid accent bar across the top, name and role under it, tagline below a thin rule.
  - **Gallery** (light, warm white): generous whitespace, a short accent rule under the name, no bar.
  - **Results** (light, white): a vertical accent band down the left edge, tagline set larger because results templates lead with outcomes.
- The exact sizes and spacing are settled by rendering the four cards and looking at them (see Tests), not fixed in this document.
- Constraint for every preset: one page of 1200×630, text only from the profile, no images, no template content other than the accent.

### Accent colour

- Light cards use `TemplateView.CvAccent` as is, so the image and the CV are the same colour.
- The dark Showcase card needs a lighter tone:
  - If the owner picked an accent, its `dark.accent` tone (the one the site uses on its dark theme).
  - Otherwise `CvAccent` mixed toward white in fixed steps until its contrast with the card background is at least 4.5:1. The result is
    deterministic, so a test can pin it.
- A value that is not six-digit hex never reaches the drawing code: the same guard as `CvAccent` (falls back to `CvSections.DefaultAccent`).
- **Visible change:** Software with no accent picked moves from `#60A5FA` to the lightened `#1D4ED8` (a slightly different blue). Accepted, so
  every Showcase template (Data & Analytics, Product & Project Management included) shows its own colour. Recorded in the plan doc.

### Which template

- `/og.png` resolves the **saved** template through `TemplateResolver`, never an owner preview. The response is cached for everyone, as for the sitemap.
- `OgImage.Generate` gains the style and accent as parameters; the endpoint builds both. The name, role, domain label and tagline text are unchanged.

### Fitting text

- The card is one page. Long text must not spill onto a second page, because `images.First()` would silently drop it. The name and tagline get
  a line cap with an ellipsis; the role is capped likewise. The caps are chosen from the rendered long-name preview, not guessed.
- The glyph check from 6c (every printed character is in a bundled font) still covers the new strings; no new character is introduced
  unless it is added to that test.

## Tests

- `OgStyle.For` is total over `Archetypes.Known`, falls back for an unknown value, and the four presets are pairwise distinct.
- Contrast: for every shipped template, with no accent picked and with each accent it offers picked, the drawn accent against the card
  background is at least 4.5:1 (a computed check, not a look).
- `/og.png` returns a valid 1200×630 PNG for one template of each archetype; templates in different archetypes give different bytes; the same
  archetype with a different accent gives different bytes.
- Switching template and switching accent each change the image served after the change (cache eviction), and an owner preview does not change
  what an anonymous visitor gets.
- The existing tests that compare `/og.png` bytes after a hero change still pass unchanged.
- Preview PNGs: like `CvPdfPreviewTests`, an opt-in test writes the four cards (and a long-name, long-tagline card per preset) when an environment
  variable names a folder. All eight are opened and looked at before the phase is called done; the record says which were seen.

## Out of scope

- Per-page share images (blog and project covers already override through `ViewData["OgImage"]`).
- The CV's own look, ATS services, admin, or any change to `Cv.cshtml`.
- Scripts the bundled fonts lack (CJK, Arabic, emoji): the 6c known gap, unchanged.
- A new migration, CSP change, package, or script. Not run against a real SQL Server (no migration).

## Risks and notes

- Depends on PR #63. If 6c changes in review, 6d is rebased onto it; if 6c merges first, 6d is rebased onto `develop` before its own PR.
- Both phases edit the plan doc; resolve by hand, keeping both records.
- Social platforms cache link previews for days, so a template change may not show on an already-shared link until the platform refetches.
  The route is correct at once; this is outside the app.
