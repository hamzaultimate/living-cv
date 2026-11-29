# CV ATS scoring

How the owner's "CV check" score is produced. The rule scorer was added in PR #12; Phase 6b (this document's current form) moved the
score from a committed report on the public `/cv` page to an owner-only admin page computed from the database.

## What the owner sees

**Admin > Tools > CV check** (`/admin/cv`): a score out of 100, the points behind it ("70 of 90 points available"), and one row per rule
with Pass, Fix or Not applicable, what was found, and where to go next: a failing rule links to the editors that fix it, and a rule whose section is
not on the CV ("Not applicable") links to the Sections page, where the section can be switched back on. Only the signed-in owner can open it.
The public `/cv` page shows no score, findings or critiques.

The score is computed each time the page opens, from the same `CvData` the `/cv` page and the PDF render
(`PortfolioContentService.BuildCvDataAsync`, for the saved template), so it is always current after any edit, import, wizard publish,
section change or template switch. Nothing is stored.

## Pieces

| Piece | File | Role |
|---|---|---|
| Rule scorer | `src/Portfolio.Web/Services/CvAtsRuleScorer.cs` | Pure, deterministic: 8 weighted rules, applicability, rescaled 0–100 score |
| Check service | `src/Portfolio.Web/Services/CvCheckService.cs` | Builds the CV, scores it, maps findings to rows with fix links |
| Page | `src/Portfolio.Web/Pages/Admin/Cv.cshtml` | Read-only `/admin/cv` |
| Report model | `src/Portfolio.Web/Services/CvAtsReport.cs` | Used only by the offline tool |
| Offline tool | `tools/CvAtsReview/Program.cs` | Maintainers' tool; optional Claude review |

## The rules

`CvAtsRuleScorer.Score` runs 8 checks against `CvData`, weighted to sum to 100:

| Check | Points | Passes when | Not applicable when |
|---|---|---|---|
| Contact | 15 | Email present plus at least one other contact method | never |
| Summary | 10 | Summary is 40–500 characters | never |
| Experience | 15 | At least one entry, and every entry has Company/Title/Start | experience is not on the CV |
| Impact | 20 | ≥50% of experience-highlight / project-impact lines contain a digit, `%`, `$`, `€` or `£` | neither experience nor projects is on the CV |
| Length | 10 | No highlight, project summary or impact line exceeds 220 characters | never |
| Skills | 10 | At least one skill group, none empty | skills is not on the CV |
| Dates | 10 | All experience dates use one format (`Mon YYYY` or `YYYY`) | experience is not on the CV |
| Bonus | 10 | At least one certification or featured project | neither certifications nor projects is on the CV |

"On the CV" means in `CvData.SectionOrder`: the template's CV order minus the sections the template or the owner switched off. A rule
that is not applicable earns and costs nothing, and the score is `round(points earned / points available × 100)`. Hiding a section is
neither rewarded nor punished. A section that is on but empty still counts and fails: switched off means "not part of this CV", empty
means "part of the CV with nothing in it". Rows of a section that is not on the CV are not scored. With no `SectionOrder` (the offline
tool and the scorer's unit tests) every rule applies.

## The offline tool and the optional AI half

`tools/CvAtsReview` reads the demo persona's seed content and `appsettings.json` (no database), runs the same scorer and writes
`artifacts/ats-report.json` (git-ignored). If `ANTHROPIC_API_KEY` is set it also calls Claude (`claude-opus-5`, structured JSON output)
for a 0–100 impact/clarity score with up to 3 strengths and 5 critiques, combined as
`CombinedScore = round(0.5 × ruleScore + 0.5 × aiScore)`. Without the key it writes a rule-only report. The web app never calls Claude and
never holds a key; an in-app AI review is not part of this phase.

```bash
dotnet run --project tools/CvAtsReview
```

Nothing needs regenerating or committing when content changes: the owner's score is live.

## Known limits

- The content service returns empty lists when a database query throws, so a database failure would show a low score instead of an error.
- "Quantified" is a proxy (a digit or currency mark in the line). Rules are the same for every template; per-archetype rules are a possible later phase.
