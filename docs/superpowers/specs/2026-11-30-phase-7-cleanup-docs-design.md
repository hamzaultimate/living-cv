# Cleanup, docs and accessibility pass (Phase 7): design

Date: 2026-11-30. Branch: `feature/phase-7-cleanup-docs`, based on `origin/develop` at `a6dc2af` (Phase 6c merged).
Roadmap: `docs/templates-and-onboarding-plan.md`, "Phase 7: Cleanup and docs". Phase 6d (`/og.png` per template, PR #64) is open and independent:
this phase does not touch the share image. Both edit the plan doc, so whichever merges second resolves a docs-only conflict.

## Goal

Bring the documentation, the config comments and the deploy guidance in line with what the code does after Phases 0 to 6, and
audit the public site for accessibility and Lighthouse problems across all ten templates, fixing what the audit finds.

## Decisions already taken

- One spec, one branch, one PR for all four items (docs, config, deploy guide, accessibility pass), delivered as separate commits.
- `Seed:Mode=Authoritative` stays, documented as an advanced, destructive opt-in. No behaviour change.
- The accessibility and Lighthouse pass is a one-off audit with fixes, recorded in the plan doc. No new CI job, package or script.

## Today

- The README, `docs/new-user-guide.md` and `CONTRIBUTING.md` were written before onboarding existed. They tell a new owner to edit the
  `Site` section of `appsettings.json` and the seed files, and they say content never belongs in Razor pages.
- The `Site` section is not dead. `SiteOptions` is both the config binding and the model every page reads through `ISiteProfileProvider`.
  The section is used as: the fallback when the database cannot be read (`SiteProfileProvider.LoadAsync`), the source of the profile row on a
  database that has none (`LoadOrCreateAsync`), the placeholder the setup wizard compares against (`OnboardingService`), and the source of the
  overwrite under `Seed:Mode=Authoritative`. An audit of every `GetSection`, `GetValue` and configuration indexer in `src/` found only
  `Site`, `Uploads`, `Seed:Mode`, `Setup:Key` and `ConnectionStrings:Default`; no key in `appsettings*.json` is unread.
- Uploads and deployment advice is stated three times (README, new-user guide, the comment on `Uploads:Path`) and there is no standalone guide.
  The bundled FTPS pipeline (`pipelines/templates/ftps-deploy.yml`) uploads with `clean: false` and `cleanContents: false`, which is the only reason
  the default `App_Data/uploads` survives a deploy. It is not a guarantee of any other host.
- No Lighthouse or axe tooling exists in the repo. CI runs build and test only. There are accessibility tests (for example
  `OnboardingAccessibilityAccentTests`) but nothing that audits a rendered page in a browser.

## Design

### 7.1 Docs

Rewrite in place, one source of truth per fact (approach A: no new docs structure, no repeated detail).

- **README.** The "Identity & copy" setup path becomes: run the app, open `/setup` once, use the admin. The `Site` section is described as the first-run
  starting point and fallback. Features and the project-structure tree match the current code. Uploads and deployment detail is replaced by a link to the
  deploy guide (7.3).
- **`docs/new-user-guide.md`.** The sections that tell the owner to edit `appsettings.json` and seed files for content become advanced notes for fork
  maintainers. The wizard and admin flow is the main path. Uploads detail moves to the deploy guide and is linked.
- **`CONTRIBUTING.md`.** "No content in Razor pages" becomes "no content outside templates and the DB" (the roadmap's own wording), and the lines that point
  at `appsettings.json` or the seed files as the place for content are corrected.
- **`docs/templates-and-onboarding-plan.md`.** The Phase 6a status line, the Phase 6 summary and the Phase 7 entry are brought up to date, and Phase 7 gets
  its record (what changed, how it was run, what was not looked at).
- **Method.** Every sentence that changes is checked against the code or the running app first. A claim that cannot be checked is removed or marked as not verified.
- **Left alone.** `docs/build-plan.md` and `portfolio site build specs.md` are historical and stay as they are.

### 7.2 Config

Comment-only edits in `src/Portfolio.Web/appsettings.json`:

- `Site`: say it is the first-run starting point and the fallback, and that the admin UI holds the real content after setup.
- `Seed:Mode`: say `Authoritative` deletes and overwrites admin edits at every start and is for fork maintainers who manage content as files.
- `Uploads:Path`: point at the deploy guide.

No key is added, renamed or removed. If the doc sweep or a test finds a stale reference to something that no longer exists (for example a comment or
doc line naming a deleted file), it is removed in this phase with a test where one can fail.

### 7.3 Deploy guide

New file `docs/deploying-with-persistent-uploads.md`. It covers, and only claims what this repo shows:

- What must persist across deploys: the database, the uploads folder (`Uploads:Path`), and the `Setup__Key` (server side only, never committed).
- The bundled pipeline: what it does with the target folder, and that `App_Data/uploads` survives only because the upload does not clean.
- The rule for any host that replaces the whole site folder (a clean upload, a container image, a new slot): set `Uploads__Path` to a location outside the
  deployed folder. Examples: a Windows absolute path, a Linux absolute path, a Docker volume mount.
- Write permission for the app's process identity.
- How to verify: upload a photo at `/admin/photo`, redeploy, confirm the photo still loads.
- Backup and restore: the database and the uploads folder together. The JSON export does not include pictures.
- For a host this repo cannot show (for example slot swaps on a specific platform), the guide says to check that host's behaviour, not what it does.

### 7.4 Accessibility and Lighthouse pass

- **Build and run.** A Release build of the app on a scratch database, each of the ten templates published through the wizard with its sample content.
  The setup follows the working-folder gotchas in memory (LF export for `app.css`).
- **Pages.** Home, work, one case study, About, experience and contact, for each template (60 pages).
- **Tools.** Lighthouse (accessibility, SEO, best practices, performance), run against the localhost build, plus keyboard and focus checks in a driven browser
  (tab order, visible focus, skip link, menu, theme toggle, a form). If Lighthouse or a browser cannot run on this host, that is recorded and the pass is
  completed with the driven browser and what it can measure, and the record says so.
- **Bar.** Fix every accessibility failure the audit finds. Fix any other category under 90 where the fix is cheap and local to a template, partial or the
  shared layout. Everything else is recorded as a known gap with its score.
- **Constraints.** Software's parity snapshots keep passing, or are changed on purpose in a named commit. `app.css` is regenerated from an LF export. No CSP
  change, no new script or package, no migration.
- **Record.** The plan doc gets a table of before and after scores per template, each fix, and the gaps. Performance numbers are localhost and indicative only,
  and the record says so.
- **Tests.** Each fix that changes markup gets a test that fails without it where a test can express it (a label, a landmark, an accessible name, contrast
  of a colour pair). Pure visual fixes are shown by the before and after audit.

## Delivery

One branch, commits grouped as: spec, docs (7.1), config comments (7.2), deploy guide (7.3), accessibility fixes (7.4, one commit per kind of fix), the
record. The working agreement applies: an independent Opus review (the `quality-reviewer` agent) of the whole branch before merge, and its findings fixed.
Nothing is pushed or merged without the owner's say-so.

## Verification

- `dotnet build Portfolio.slnx -p:TailwindRequired=true` has 0 warnings and 0 errors.
- `dotnet test` is run and reported as it ran. `ImageProcessorTests` crashes the test host on this machine, so it is excluded and said to be excluded; the two
  known CRLF-only failures (`SoftwareParityTests.DemoPersona_RendersByteForByteLikeTheSnapshots`,
  `OnboardingAccessibilityAccentTests.WithNoAccentPicked_ThePublicPageHasNoAccentOverride`) are expected on this checkout and are checked on an LF export.
- A relative-link check over `README.md`, `CONTRIBUTING.md` and every file in `docs/` that was edited: every `](path)` target exists, and every anchor that
  is linked exists as a heading.
- Before and after audit scores for the 60 pages.

## Acceptance criteria

1. A new owner following the README reaches a published site through `/setup` and the admin, without editing `appsettings.json` or a seed file.
2. No doc says to put content in `appsettings.json`, a seed file or a Razor page, except where it is marked as the advanced fork-maintainer path.
3. `CONTRIBUTING.md` states the rule as "no content outside templates and the DB".
4. `appsettings.json` comments describe `Site`, `Seed:Mode` and `Uploads:Path` as the code uses them; the file has the same keys and values as before.
5. `docs/deploying-with-persistent-uploads.md` exists, is linked from the README and the new-user guide, and the uploads advice is stated once.
6. The relative-link check passes on every edited doc.
7. The audit covers 10 templates by 6 pages, and the plan doc records the scores before and after, each fix and the remaining gaps.
8. After the fixes, no audited page has an accessibility failure that Lighthouse reports, or each remaining one is listed as a gap with its reason.
9. Build and tests are as in Verification, with what was not run stated.

## Out of scope

- Removing `Seed:Mode=Authoritative` or the `Site` overwrite.
- A CI accessibility or Lighthouse job, or any automated guard against future regressions.
- Rewriting `docs/build-plan.md` or `portfolio site build specs.md`.
- Per-host deployment recipes this repo cannot verify.
- Real-user performance (CDN, hosting, caching); the audit is localhost.
- The Phase 6d follow-ups (the `/og.png` cold-start cache guard, `IsHex` using `\z`), which belong with the share image.

## Risks

| Risk | Mitigation |
|---|---|
| A doc rewrite states something the code no longer does | Each changed claim is checked against the code or the running app; unverified claims are removed |
| An accessibility fix changes Software's public output | The parity snapshots run unedited; a deliberate change is its own commit with the diff shown |
| The audit tools do not run on this host | Recorded plainly; the pass continues with the driven browser and says what was not measured |
| 6d and Phase 7 both edit the plan doc | Docs-only conflict, resolved by whichever merges second |
