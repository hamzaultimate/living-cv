# PDF fonts and per-archetype CV layouts (Phase 6c): design

Date: 2026-11-29. Branch: `feature/phase-6c-pdf-fonts-layouts`, based on `develop`.
Roadmap: `docs/templates-and-onboarding-plan.md`, "Phase 6: CV output per template". Phase 6a (order, headings, accent) is merged.
Phase 6b (the owner-only CV check) is built on `feature/phase-6b-cv-check` and is independent of this work: this phase does not touch
`CvAtsRuleScorer`, the ATS services or `Cv.cshtml`.

## Goal

1. `/cv.pdf` and `/og.png` render on every host, with the same fonts everywhere.
2. The four layout archetypes print visibly different CV PDFs (header, type scale, heading treatment, impact marker), while the
   output stays a single column of real text that ATS parsers read in order.

## Today

- `CvDocument` and `OgImage` both ask for `FontFamily("Arial")`. QuestPDF 2026.x no longer reads system fonts, so on a host without
  Arial both throw (`/cv.pdf` returns HTTP 500). `FontFamily("Arial")` predates Phase 6a, so 6a did not cause it.
- `QuestPDF.Settings.CheckIfAllTextGlyphsAreAvailable` (on by default) also throws when a character is missing from the font. This is
  the "▸" limit recorded since Phase 4a: any project with impact lines cannot be rendered on such a host.
- Four tests set `ThrowOnMissingFontFamilies = false` (`AdminApp`, `CvOutputTests`, `PublicRouteSmokeTests`, `DatabaseBackedProfileTests`),
  so no test has ever met the failure.
- The only bundled fonts are two `.woff2` web fonts in `wwwroot/fonts`, which QuestPDF cannot load.
- All templates print one layout; only order, headings, status words and accent differ (Phase 6a).
- Archetypes: `showcase` (Software, Data & Analytics, Product & Project Management), `credentials` (Healthcare, Education),
  `gallery` (Design & UX, Photography & Film), `results` (Marketing & Content, Sales & BD, Finance & Accounting).
  `TemplateView.Archetype` already exposes it.

## Design

### Fonts

- Bundle one open-licence (OFL) TTF family, regular and bold (italic only if a layout uses it), in `src/Portfolio.Web/Assets/Fonts/`,
  copied to the output as content. They are not served from `wwwroot`. The licence file ships beside them.
- `PdfFonts.Register()` registers them with QuestPDF's `FontManager` once, before the first render, from `Program` (next to the
  existing `QuestPDF.Settings.License` line). It is idempotent and does not depend on the working directory (it resolves the folder from
  `AppContext.BaseDirectory`).
- `CvDocument` and `OgImage` use that family. The "▸" marker (and every other printed character) must be in it. If the chosen family
  lacks "▸", the impact marker comes from a small symbol font registered the same way, not from dropping the marker for Showcase.
  The font is picked by running the glyph test below, not by eye.
- Missing font files are a start-up failure (a clear message naming the path), not a request-time 500.

### Layout presets

- `CvPdfStyle` is a small immutable record resolved from the archetype by one function (`CvPdfStyle.For(archetype)`), the way layout
  partials are chosen: by archetype, never by template key. An unknown archetype gets the Showcase preset.
- `CvData` gains `Style` (default: the Showcase preset), set by `BuildCvDataAsync` from `template.Archetype`.
- Parameters (all rendered by the one `CvDocument`):

| Parameter | Values |
|---|---|
| Header | stacked (today) or banded: a full-width accent rule under the name block |
| Base size and section spacing | compact, regular, airy |
| Heading treatment | upper-case with a rule (today), plain bold accent, accent block |
| Impact marker | "▸", "•", "–" |
| Contacts | one line with separators (today) or stacked |

- Presets: Showcase = today's look (apart from the font). Credentials, Gallery and Results each get a distinct combination, chosen
  so the three differ from Showcase and from each other in at least header, heading treatment and marker.
- Constraints that hold for every preset: one column, no text in images, no text boxes or tables used for layout, reading order equals
  visual order, headings are real text. Section order and accent still come from 6a (`SectionOrder`, `Accent`).

### Tests

- Every shipped template renders `/cv.pdf` with `ThrowOnMissingFontFamilies = true` and glyph checking on, over content with impact
  lines. The four places that turn the check off stop doing so.
- A glyph test asserts every character `CvDocument` and `OgImage` can print (the literals in the code plus the marker set) is in the
  registered fonts.
- For identical content, the PDFs of the four archetypes are pairwise different (byte comparison, as in 6a); the 6a order and accent
  tests still pass unchanged.
- `CvPdfStyle.For` is total over `Archetypes.Known` and falls back for an unknown value.
- A text-extraction check on one PDF per archetype confirms the sections come out in the template's order.
- `/og.png` returns a PNG with the fallback setting off.
- Missing font file: start-up failure with the path in the message.
- Real-browser style check at the end: render each archetype's PDF to an image and look at it (the first time PDFs can be seen).

## Out of scope

- `/og.png` taking the template's look (this phase fixes only its font).
- Multi-column, sidebar, photo or thumbnail layouts (they read badly in ATS parsers).
- Any change to the HTML `/cv`, the ATS services or the admin.
- Italic or additional weights beyond what a preset uses.

## Risks and notes

- The font file adds roughly 0.5 to 1 MB to the publish output. Accepted, so the output is identical on every host.
- Software's PDF changes only by its font (Arial to the bundled family). No test compares it with a stored file, so nothing is
  re-baselined, but the change is visible and noted in the plan doc.
- Licence: only OFL or equivalent fonts, with the licence text shipped. Verify the text before committing the files.
- Phase 6b's branch edits `Cv.cshtml` and tool files; this phase edits `CvDocument.cs`, `OgImage.cs`, `Program.cs` and tests, so the
  two merge in either order. Both touch the plan doc; resolve by hand.
