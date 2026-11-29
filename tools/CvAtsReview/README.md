# CvAtsReview

Offline console tool for maintainers. It scores the demo persona's CV content with the same rule scorer the app uses and, if
`ANTHROPIC_API_KEY` is set, adds a Claude impact/clarity review. The result is written to `artifacts/ats-report.json` at the repo root
(git-ignored); nothing in the web app reads it.

```bash
dotnet run --project tools/CvAtsReview
```

Reads seed JSON and `appsettings.json` directly — no database or running web app needed. Without the API key the tool writes a rule-only report.

Site owners do not need this tool: the signed-in owner's own score is computed from the database at **Admin > Tools > CV check**
(`/admin/cv`). See [docs/cv-ats-scoring.md](../../docs/cv-ats-scoring.md) for the rules, how "not applicable" works and what the tool is for.
