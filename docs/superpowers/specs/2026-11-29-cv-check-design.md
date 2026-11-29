# CV check (Phase 6b): an owner-only ATS score computed from the database

Date: 2026-11-29. Branch: `feature/phase-6b-cv-check`, based on `origin/develop` (3118c59).
Roadmap: `docs/templates-and-onboarding-plan.md`, "Phase 6: CV output per template", second half. The first half (6a: `/cv` and `/cv.pdf`
follow the template) is merged. Still out of Phase 6b: per-archetype PDF layouts, `/og.png`, the PDF font gap.

## Goal

Replace the committed demo report with a score that describes the signed-in owner's own CV, and show it only to that owner.

Today a console tool scores the demo persona and commits `Seed/ats-report.json`; `CvAtsReportProvider` reads the file and the public `/cv`
page draws a badge and a rules panel from it. On every site that is not the demo (wizard-published sites, the starters) the badge describes
someone else's CV: the Education starter's `/cv` said "4 experience entries" for a 3-entry site. The scorer itself is a pure function of
`CvData`, which `PortfolioContentService.BuildCvDataAsync` already builds from the database in the template's own order and wording, so the
score can be computed in-process, from the same data the CV page and PDF render.

## Decisions (confirmed with the owner)

1. **Audience: owner only.** The score and findings live in the admin area. The public `/cv` shows no score, no findings and no critiques.
2. **Rules only in the app.** The in-app check is the deterministic rule scorer: no network call, no API key, no third-party data flow. The
   Claude "impact and clarity" review stays in `tools/CvAtsReview` for maintainers. An in-app AI review is a possible later phase.
3. **Compute on view, store nothing.** The roadmap said "stored on the profile". Content is written from five services (`ContentEditor`,
   `ProfileEditor`, `OnboardingService`, `StarterContent`, `SiteProfileProvider`) plus import and template switching, and a template switch
   or a hidden section changes the score without any content row changing. A stored value would need a hook on every path or an interceptor;
   computing when the page opens (a few small queries) is always correct, needs no migration and has nothing to go stale. The plan text is
   updated to say so.
4. **A rule whose section is not on the CV is "not applicable", and the score is rescaled.** Hiding a section is neither rewarded nor punished.
5. **Reachable from the menu only.** One item under **Tools** in the admin menu. No dashboard tile.

## Design

### Scorer: `CvAtsRuleScorer`

`Score(CvData)` keeps its name and the 8 rules and weights (Contact 15, Summary 10, Experience 15, Impact 20, Length 10, Skills 10, Dates 10,
Bonus 10). Changes:

- `CvAtsFinding` gains `bool Applicable = true` (a trailing optional member, so existing constructions compile). A not-applicable finding has
  `Passed = false` and a message saying the section is not on the CV; it earns and costs nothing.
- Applicability comes from `CvData.SectionOrder`, the template's order minus the sections that are switched off (Phase 6a):

  | Rule | Not applicable when |
  |---|---|
  | Contact, Summary, Length | never (Length passes vacuously when there are no lines, as today) |
  | Experience, Dates | `experience` is not in `SectionOrder` |
  | Skills | `skills` is not in `SectionOrder` |
  | Impact | neither `experience` nor `projects` is in `SectionOrder` |
  | Bonus | neither `certifications` nor `projects` is in `SectionOrder` |

  A section that is on but empty still counts and still fails, as today: switched off means "not part of this CV", empty means "part of the CV
  with nothing in it".
- `CvAtsRuleReport.Score` is `round(earned / available * 100)`, where `available` is the sum of the weights of the applicable rules. Contact and
  Summary always apply, so `available` is at least 25 and there is no division by zero. With every rule applicable `available` is 100 and the
  score is the plain sum, exactly as now.
- A `CvData` with `SectionOrder == null` (the offline tool, the existing scorer tests) treats every rule as applicable, so those results are
  byte-identical to today's.
- `CvAtsRuleReport` also exposes `PointsEarned` and `PointsAvailable` so the page can say "78 of 90 points" next to the rescaled score.

The scorer stays a static pure class; the rules do not change in this phase (the digit proxy for "quantified", the `Mon YYYY` date format
and the 220-character limit are all kept). Per-archetype rule tuning is out of scope.

### Service: `CvCheckService` (scoped)

Reads the saved site profile and the template in effect, calls `PortfolioContentService.BuildCvDataAsync(site, template)`, runs the scorer and
returns a view model: the score, the points, and one row per rule (category, status Pass / Fail / Not applicable, message, and the admin URL
that fixes it). The fix links come from one table in this class, keyed by rule category:

| Rule | Fix link |
|---|---|
| Contact, Summary | Profile basics (`/admin/profile`) |
| Experience, Dates | the experience editor (`/admin/content/experience`) |
| Impact, Length | the experience editor (first) and the work editor, both listed |
| Skills | `/admin/content/skills` |
| Bonus | `/admin/content/certifications` and the work editor |

Section names on the page come from the template's wording (`EditorView`), as the rest of the admin does. A section that is switched off has no
fix link; its row says "Not on your CV" and points to Sections.

### Page: `/admin/cv` ("CV check")

A read-only Razor Page in the existing admin layout, using `AdminPageModel` and the owner authorisation every admin page uses; no form, no
POST, no stored state, so it cannot collide with the editors' concurrency stamps. It shows:

- the score (large), "N of M points", and a one-line reading ("Every applicable check passes" or "K checks to fix");
- the rule list: status mark plus words (never colour alone), the finding message, and a "Fix" link on a failing row;
- links to view `/cv` and download `/cv.pdf`, and a note that only the owner sees this page.

Menu: one new item "CV check" in the **Tools** group of `AdminMenu.Build`, after Transfer. The breadcrumb and current-item logic already work
from the menu model, so the page needs no extra wiring beyond the item.

### Removed

- The badge and rules panel in `Pages/Cv.cshtml`, the `AtsReportProvider` injection and the `atsReport` local.
- `CvAtsReportProvider`, its `Program.cs` registration, `CvAtsReportProviderTests`, and `src/Portfolio.Data/Seed/ats-report.json`.
- `CvAtsReport` stays (the offline tool still builds it); only the web app stops reading it.

### Offline tool: `tools/CvAtsReview`

Still reads seed content and runs the scorer, optionally with the Claude review. The only change is the output: it writes
`artifacts/ats-report.json` under the repo root (`artifacts/` is already git-ignored) instead of `Seed/`, so nothing in the repo or the web
app depends on a committed report. Its README and `docs/cv-ats-scoring.md` say so.

## Error behaviour

- An owner who is not signed in is sent to login like every admin page; the public site has no route to the page.
- `PortfolioContentService` returns empty lists when a query throws (existing behaviour), so a database failure would show a low score rather
  than an error. Not changed here; recorded as a known gap.
- The scorer does not throw on any `CvData`: null-safe over empty lists, and a blank summary or contacts list simply fails its rule.

## Testing

Each acceptance criterion below has a test, or a stated manual check.

1. **Scorer**: every rule in its applicable and not-applicable form; the rescale arithmetic with one and with several rules not applicable;
   `SectionOrder == null` gives today's score and findings exactly (the existing scorer tests keep passing unedited); a section that is on but
   empty still fails; the all-not-applicable minimum (only Contact and Summary apply) divides correctly.
2. **Service**: against a SQLite database seeded from each of several templates' starters (Software, Education, Finance, Healthcare, Photography):
   the entry counts and the section list come from that site's rows (Education reports its 3 entries, not the demo's 4); switching a section off in
   the sections settings turns its rules to not applicable and rescales; switching the template changes the rows' wording.
3. **Page**: requires the owner (anonymous is redirected to login); renders for each template with that template's wording; the menu item is
   present, current on the page and in the breadcrumb; every failing row has a fix link that returns 200 for the owner; status is carried by
   text, and the page has one `h1` and no skipped heading level.
4. **Public `/cv`**: contains no "ATS", no score and no finding text for any template. The Software `/cv` snapshot loses only the
   `<details>` block with `ATS Score: 80/100`; that is the one expected change to Software's public output and is recorded in the plan.
5. **Removal**: nothing in `src` references `CvAtsReportProvider` or `ats-report.json` (a grep test, like the layout-name guards).
6. **Tool**: `dotnet build tools/CvAtsReview` succeeds and its score for the seed data is unchanged (80); it writes under `artifacts/`.
7. **Mutation checks** on the new logic, as in earlier phases: an applicability condition inverted, the rescale denominator left at 100,
   an on-but-empty section treated as not applicable, the menu item removed, the auth attribute dropped, the badge left on `/cv`.
8. **Manual, in a real browser**: sign in, open Tools > CV check on a fresh wizard-published site and on the demo; hide Skills in Sections and see
   its rule become not applicable and the score rescale; follow a Fix link; check `/cv` anonymously shows no score; keyboard and 390 / 768 / 1280 px.

Quality bar: the real build, test and lint commands are run and their output reported; on this Windows host two tests are known to fail on the
CRLF checkout (`SoftwareParityTests.DemoPersona_RendersByteForByteLikeTheSnapshots` and
`OnboardingAccessibilityAccentTests.WithNoAccentPicked_ThePublicPageHasNoAccentOverride`), so the suite is also run on an LF export, the way CI builds it.

## Out of scope

An in-app Claude review, stored or historical scores, a dashboard tile, per-archetype rules or weights, keyword matching against a job
description, PDF layout variants, `/og.png` and the PDF font gap (the rest of Phase 6), and the Phase 7 docs pass beyond the three files named below.

## Docs touched

`docs/templates-and-onboarding-plan.md` (Phase 6 text, "computed on view" and why; a "Phase 6b" notes section), `docs/cv-ats-scoring.md` (rewritten for
the in-app check and the offline tool), `README.md` (the ATS paragraph and the file list), `docs/new-user-guide.md` (the regenerate-the-report step),
`tools/CvAtsReview/README.md` (the new output path).

## Open questions

None blocking. Recorded for the owner: whether the fix-link table should name the work editor with the template's own label (the plan is yes,
through `EditorView`, as the menu does), and whether a later phase wants the score on the dashboard.
