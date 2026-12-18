# Profession templates, onboarding wizard, and UI-managed content

Plan for turning Living CV from a software-engineer portfolio into a multi-profession
portfolio + CV product, with a first-run wizard and a UI that replaces seed-file editing.

## 1. What the code does today (and what blocks this)

| Area | Today | Why it matters |
|---|---|---|
| Identity | `Site` section of `appsettings.json`, bound to `SiteOptions`, injected as `IOptions<SiteOptions>` in layout and pages | A UI cannot edit it. Needs a DB-backed profile. |
| Content | JSON files in `Portfolio.Data/Seed/`, applied by `PortfolioSeeder` | The seeder is **authoritative**: on every startup it deletes rows not in the JSON. Any UI edit would be wiped on the next restart. This must change before any editing UI ships. |
| Auth | None (`UseAuthorization()` with no scheme) | Admin UI needs owner login. |
| Software bias | `CvSkillGroupOrder` hardcodes "Backend / Cloud/DevOps / Embedded/IoT"; `Index.cshtml` hardcodes ".NET & AI" and "9+ years building .NET systems" in title and description; GitHub/Talks/Tech fields are first-class | Copy and structure must come from the template, not the Razor pages. |
| CV | One QuestPDF layout (`CvDocument`), one HTML page (`Cv.cshtml`) | Needs per-template variants. |
| ATS badge | `ats-report.json` generated offline from seed data and committed | Meaningless once content is per-user and edited in the UI. Must be computed from DB content. |
| Images | `wwwroot/img`, shipped at publish time over FTPS | User uploads need storage outside the publish output or they get overwritten on deploy. |
| Tests / CI | One placeholder test; CI only builds | Add real tests before refactoring the data path. |
| Styling | Tailwind compiled at build time | Templates must be switchable at runtime, so they have to be driven by CSS variables and precompiled classes, not by generating CSS per user. |

## 2. Key decisions

**D1. Single owner per deployment (assumed, please confirm).** "New user" means whoever deploys
and claims a fresh instance. This is how the app is built today (one `Site`, one DB). True
multi-tenant hosting (many users, one deployment, subdomains) is a different and much larger
project (tenant id on every table, routing, billing). The plan keeps that door open by putting
all profile data behind one `ISiteProfileProvider`, but does not build it.

**D2. A template is two independent things, not ten bespoke sites.**
- *Profession preset* (data): section list and order, labels ("Case study" vs "Campaign" vs
  "Publication"), skill groups, which entry fields are shown, starter copy and metric ideas.
- *Visual layout* (code): one of 4 layout archetypes plus a colour/typography theme.

Ten professions map onto four archetypes, so we build four layouts and ten presets.

**D3. Keep the existing tables.** Do not rename `Project`/`Experience`/`Skill`. The preset
supplies display labels and hides unused fields. This avoids a risky migration and keeps the
existing software template working unchanged. *Recorded exception (4b-2):* one additive nullable `SiteProfiles.ConcurrencyStamp` column (migration
`AddProfileConcurrencyStamp`, a single `ALTER TABLE ... ADD ... NULL`), because the profile is edited from several tabs and pages and would otherwise be last-write-wins. No rename, no data change.

**D4. Seeds become demo/starter data only.** Seed runs only when the DB is empty, and only
loads the sample persona if the owner picks "start with sample content". After that the DB is
the source of truth.

**D5. Take-over protection.** A public `/setup` route is an account-takeover risk on a deployed
site. First-run setup requires a one-time `Setup:Key` supplied via environment variable.

## 3. The 10 templates

| # | Profession | Archetype | Leads with | Notes |
|---|---|---|---|---|
| 1 | Software & IT | Showcase | Case studies, tech stack | Existing site, becomes the reference template |
| 2 | Data & Analytics | Showcase | Projects with metrics, tools | Reuses the showcase layout |
| 3 | Product & Project Management | Showcase | Outcomes, roadmaps shipped | Reuses the showcase layout |
| 4 | Design & UX | Gallery | Image-first work grid, case studies | Needs media-heavy cards |
| 5 | Photography, Film & Creative | Gallery | Full-bleed galleries, video | Reuses the gallery layout |
| 6 | Marketing & Content | Results | Campaign metrics, writing samples | Metrics band is the hero |
| 7 | Sales & Business Development | Results | Quota attainment, deals, logos | Reuses the results layout |
| 8 | Finance & Accounting | Results | Quantified impact, credentials | Conservative theme, CV-first |
| 9 | Healthcare | Credentials | Licences, registrations, clinical experience | Compliance wording (no patient data) |
| 10 | Education & Academia | Credentials | Teaching, publications, courses | Reuses the credentials layout |

Not in the first ten, kept as backlog: Legal, Skilled trades, Hospitality, Architecture & Engineering (non-software).

Archetype work: Showcase exists already. New: Gallery, Results, Credentials.

## 4. Phases (in priority order)

Every phase ends in a shippable, working app. Phases 0 to 4 are the critical path.

### Phase 0: Foundations (no user-visible change)
**Status: done** (merged).

- Add `SiteProfile` (singleton row): identity, hero, metrics, about, contacts, photo, `TemplateKey`,
  `ThemeKey`, `AccentColor`, section settings (JSON). `appsettings` `Site` values remain as the
  defaults used to populate it on first run.
- `ISiteProfileProvider` (cached, invalidated on save) replacing direct `IOptions<SiteOptions>`
  use in `_Layout`, pages, `/cv.pdf`, `/og.png`, sitemap.
- Change `PortfolioSeeder` from authoritative to seed-if-empty. Keep the old behaviour behind a
  `Seed:Mode=Authoritative` flag for people who still want git-managed content.
- Remove software-isms from shared code: move `CvSkillGroupOrder` and hardcoded title/description
  copy into the template preset (software preset keeps today's exact strings).
- Real tests: `WebApplicationFactory` smoke tests for every public page, seeder tests (idempotent,
  never deletes in seed-if-empty mode), profile provider tests. CI runs `dotnet test`.
- Exit criteria: output of every public page is unchanged for the demo persona.

### Phase 1: Owner auth, setup key, and uploads
**Status: done** (merged, #33).

- **One-time registration, one account only.** `/setup` creates the owner account and then
  permanently closes (returns 404) once any user exists. The database holds at most one user,
  enforced by a constraint, not just by application code. Gated by `Setup:Key`. No sign-up, no
  second account, no roles. Password reset is an out-of-band CLI command run by whoever has the
  code (`dotnet run -- reset-owner`).
- Cookie auth with hashed password, `/admin/login`, lockout, anti-forgery, secure cookie settings.
- `/admin` shell (layout, nav, flash messages) with a "Profile" editor so the first UI-managed
  data exists end to end.
- Image upload service: size and type limits, magic-byte check, re-encode with SkiaSharp (already
  a transitive dependency of QuestPDF, so no new licence), strip EXIF, generated filenames.
  Storage root is configurable (`Uploads:Path`) and served via a static file provider, so it can
  live outside the publish folder and survive FTPS deploys.
- Exit criteria: owner can log in, edit profile fields and photo, see changes live.

Implementation notes (decisions worth reviewing):
- **Identity-free auth.** One fixed account does not need a user store, roles, claims tables, email
  confirmation or external logins, so ASP.NET Core Identity's EF stack would be mostly dead weight and a
  larger attack surface. The app uses the framework's `PasswordHasher<TUser>` (PBKDF2-HMAC-SHA512, random
  salt, 210,000 iterations stored in the hash, rehash-on-login) plus cookie authentication, and one
  `OwnerAccounts` table. Password policy: 12 to 128 characters.
- **Single account in the database.** `OwnerAccounts` has `Id` as primary key and `CHECK ([Id] = 1)`, like
  `SiteProfiles`. Setup inserts without a read-then-write check, so two concurrent `/setup` posts cannot both
  win: the second insert violates the key and is answered with 404.
- **Lockout on the account row** (failed count and lockout end, so it survives restarts and applies across
  instances), 5 failures then 15 minutes. With one account every failed attempt counts against it
  whatever user name was typed, so case, whitespace or invented names cannot dodge it. The cost is that a
  stranger could keep the owner locked out, so that is mitigated in two ways rather than accepted:
  a per-client-address throttle (10 attempts per 15 minutes, in memory, IPv6 grouped by /64) that runs
  before the account counter, the sign-in gate and the hash; and a signed known-device cookie
  (`lcv-device`, Data Protection, one year, bound to a digest of the password hash) that exempts a browser
  that has signed in before from the lockout while still requiring the password and the per-address limit.
  Failed guesses from such a browser do not add to the shared count: it is not subject to the lockout, so
  counting would only lock the owner's other devices after their own typos. The cookie is bound to the
  password hash, not the security stamp, because sign-out rotates the stamp (to end other sessions) and that
  must not revoke trusted browsers; `reset-owner` changes the hash, which does. Sign-in attempts are
  serialised per instance with a 5 second bounded wait, and a decoy hash equalises timing for a missing
  account. The per-address key is the connection address: it is the real client on IIS in-process, and behind
  any other proxy it is only meaningful once forwarded headers are configured for that proxy (an
  earlier note here claimed IIS hides the address; that is wrong for in-process hosting).
- **Setup key** is compared in constant time over SHA-256 digests, must be 16+ characters, and wrong guesses
  are throttled globally (5 then 15 minutes) in memory, so a restart clears the count. `/setup` is a 404 when the key is unset, the database is
  unavailable, or any account exists.
- **Sessions:** `__Host-` prefixed, `Secure`, `HttpOnly`, `SameSite=Strict` cookie, 30 minute sliding window,
  12 hour absolute cap, and a security stamp that `reset-owner` and sign-out rotate, which ends every session.
  Renewal of the sliding window happens on `/admin` requests only (the framework's own renewal is off,
  because it cannot be switched off per path). `reset-owner` prints the account's user name; on IIS it needs
  `ConnectionStrings__Default` set in the shell it is run from.
- **Uploads** use SkiaSharp (explicit `PackageReference`: QuestPDF 2026 ships its own private Skia binding,
  so SkiaSharp is not a transitive dependency after all). Header-first size checks, orientation applied,
  metadata dropped by re-encoding from pixels, 25 megapixel / 10,000 px source caps, 1600 px output cap.
- **Output cache:** the "Generated" policy is tagged `Generated` and also varies on the profile provider's
  version. Saving the profile primes `ISiteProfileProvider` with the saved values (bumping the version) and
  then evicts the tag, so output rendered from the old profile by a request already in flight is stored under
  a key nobody asks for again. Cleanup after the commit ignores the request's cancellation token.
- **Seed:Mode=Authoritative and the admin:** it overwrites the stored profile from config once per process,
  discarding `/admin` edits, and resets the photo URL, orphaning the uploaded file.

### Phase 2: Template engine v1
**Status: done** (merged, #34).

- `TemplateDefinition` manifest (JSON, in repo): key, name, profession, archetype, section list,
  labels, skill groups, starter content, default theme.
- Razor pieces resolve layout partials by archetype; theme is a `data-template` attribute plus
  CSS variables (colours, fonts, radius), so switching templates needs no rebuild.
- Ship two templates to prove the abstraction: **Software & IT** (parity with today) and
  **Healthcare** (credentials-first, forces the non-software path to be real).
- Template switcher in admin with live preview. Switching never deletes content; sections the
  new template does not use are hidden, not dropped.
- Exit criteria: same data renders correctly in both templates; sitemap and JSON-LD follow the
  enabled sections.

Implementation notes (decisions worth reviewing):
- **Extended, not replaced.** `TemplatePreset` became `TemplateDefinition`; the catalog still loads `Templates/<key>/template.json`.
  Manifests are deserialized strictly (unknown properties rejected), validated by `TemplateValidator` and skipped with a logged
  error when invalid. `Templates/template.schema.json` documents the shape and a test keeps it in step with the model. An unknown
  key on the profile falls back to software.
- **Copy has no defaults.** Every profession-specific string (headings, empty states, status words, meta descriptions) is a required
  manifest field, so a template cannot silently inherit another profession's wording. Pages escape it with a minimal escaper so
  apostrophes and dashes render exactly as the old literals did.
- **Software parity is enforced byte for byte.** Golden HTML for 15 routes of the demo persona was captured before any change and
  is compared after normalising only tokens, nonces, asset fingerprints and the copyright year. Software adds no `data-template`
  attribute (its look is the base `:root`), so no markup changed.
- **Archetype layouts.** `Layouts/<archetype>/_Home.cshtml` composes the home page; featured work, testimonials and the contact call
  to action are shared blocks. Only the home page differs by archetype for now; other pages share one implementation driven by copy.
  Credentials is the second archetype; gallery and results were rejected by the validator until they had layouts (both now have).
- **Sections.** The template's list decides navigation, sitemap, CV and routes. A page marked `[SectionPage]` answers 404 when its
  section is disabled (also under preview). The filter marks the request and `UseNotFoundPage` turns that empty 404 into the site's styled `/not-found`
  page (GET/HEAD only), without mentioning the section. Every other 404 (unknown address, closed /setup, /admin/*) stays the plain empty
  response it always was, so the software template's public output is unchanged. The page is `noindex` and has no canonical or og:url. The owner's per-section settings on the profile (existing JSON column, no migration)
  can relabel or hide a section but never enable one the template lacks. Hidden means not shown; no row is ever removed.
- **Switching** only writes `SiteProfile.TemplateKey`, through `ProfileEditor` so the profile cache is primed (version bump) and the
  `Generated` output cache evicted, like a profile save. The method takes a catalog entry, not a string. `ThemeKey` is unused.
- **Preview** is `?preview=<key>` on public GET pages. Because public requests do not validate the session cookie, it calls the same
  session check as /admin (stamp and age) rather than trusting `User.IsAuthenticated`. It is ignored for anyone else, for keys outside
  the catalog, and for the generated endpoints (sitemap, CV PDF, share image), which always use the saved template. Responses are
  noindex, no-store and framable only by the same origin; the admin CSP gains `frame-src 'self'` on the template page only. Links
  inside a preview keep the parameter through a small preview-only script.
- **Theme** is variables only, imported into `app.css` and compiled by Tailwind; fonts and radii in the Tailwind config read variables
  with the previous values as fallbacks. Healthcare uses system fonts, so no font files were added.
- **JSON-LD** follows sections: no page, no breadcrumb for a disabled section; `seo.credentialsJsonLd` adds `hasCredential` from the
  earned certifications only, never in-progress or planned ones (Healthcare on, software off to keep its output unchanged).
- **Second review fixes.** `IsLinkable` uses the editors' own `ContentRules.IsLocalPath` / `IsHttpUrl`; the optional wording keys accept only their own tokens (validator) and are filled in one pass; a captioned video link reads "caption — Watch ..."; long unbroken words wrap in the category label, filter chips, tags and the role line (gallery utility classes only); the home grid no longer leaves empty columns; the starter wording "Mentored two second shooters"; the Design & UX and Photography & Film thumbnails were re-cropped to show the metrics and the work grid.
- **Review fixes.** The preview page has no analytics script; the Space Grotesk and JetBrains Mono preloads are emitted only for the base
  look (no theme); project image wording (`imageAlt`, `galleryLabel`, `openImageLabel`) is manifest copy; Healthcare's dark colours also
  apply when the page has no `data-theme`; the catalog is resolved at startup so a broken default manifest fails the start; expanded
  manifest-driven meta descriptions (including projects, blog and talks) are cut to 160 characters at render time; the layout
  fallback (the profile summary on pages without their own description) is left as it was to keep software output identical.
- **Known gaps.** The CV ATS badge still shows the committed demo-persona report on every template (Phase 6b). Resolved in Phase 6b: the public badge is gone; the owner's own score is at /admin/cv. Issuer logos on the
  certifications page are matched by name, as before. `/cv` and `/cv.pdf` now follow the template (done in Phase 6a, see below);
  `/og.png` keeps the software look.

### Phase 3: 4-step onboarding wizard
**Status: done** (merged, #35).

Shown on first run (after setup key) and re-runnable from admin.
1. **Template**: cards grouped by profession with thumbnail preview and "what's included".
2. **Basics**: name, professional title, email, location, short summary (title and summary are
   pre-suggested from the template).
3. **Photo**: upload with crop/preview, skippable (falls back to monogram).
4. **Review and launch**: live preview, pick starter content (blank, or profession sample),
   accent colour, then "Publish".
Progress is saved per step, so a refresh does not lose work. Keyboard and screen-reader
friendly, works on mobile.
- Exit criteria: fresh DB to a live, correct site in under two minutes, no config file edits.

Implementation notes (decisions worth reviewing):
- **Routes.** `/admin/welcome` (template), `/basics`, `/photo`, `/review`, plus owner-only `/admin/welcome/thumb/{key}` and
  `/admin/welcome/draft-photo`. All sit under the deny-by-default admin folder; every POST is antiforgery-protected with a body limit; a GET
  only reads. `/setup` now redirects to the sign-in page with `ReturnUrl=/admin/welcome`, so the first sign-in lands in the wizard (setup itself
  still does not sign anyone in). The existing exact-redirect assertion in `SetupTests` and the page-to-file mapping in `AdminAccessTests`
  were updated for this; the route enumeration now lists every wizard route.
- **"Wizard completed"** is `SiteProfile.OnboardingCompletedAt`, a nullable timestamp (also the concurrency token for publishing). The migration
  backfills it for any profile row that exists, so deployed sites are not sent into the wizard. A site whose profile row did not exist at migration
  time (an upgrade straight from before Phase 0, or a brand new database) counts as unfinished: it only gets a dashboard prompt.
- **The admin shell does not redirect an unfinished wizard.** Redirecting could trap an owner and would break every admin test; the dashboard shows
  "Continue setup" / "Skip setup" instead, and no other page is blocked.
- **Draft** is a JSON column (`OnboardingDraft`) on the existing profile row (D3 kept, additive migration with `Location`). `ToOptions` ignores it, so
  the provider, public pages, sitemap, JSON-LD, `/cv.pdf` and `/og.png` cannot see it. Draft saves deliberately do not prime the provider or evict the
  output cache (nothing public changed); publish does both through `ProfileEditor.AfterCommitAsync`.
- **Publish** is one transaction: profile row first (so an overlapping publish blocks on it and fails the concurrency check), then sample rows, then
  commit. The draft is cleared in the same save, so a double click or replay finds no draft and changes nothing. A failure part-way rolls back the
  profile and rows, removes the promoted photo copy and keeps the draft.
- **Starter content** is seed-if-empty per table and never updates or deletes (the seeder is called with `IfEmpty` regardless of `Seed:Mode`). Sample
  content brings rows only, never a profile identity or profile text. Software has no `starter.json`: its manifest says `"starter": {"source": "seed"}`,
  which loads the built-in demo persona through the existing seeder, so nothing is duplicated. On a non-empty site the tables that already have rows are
  skipped and the review step says which. The software sample rows are the existing fictional persona; they are not marked "sample" inline (the
  seed files are covered by the parity snapshots), the wizard labels them fictional.
- **Start-up seeding is deferred on a claimable, unfinished install** (a `Setup:Key` is set or an owner exists, and the wizard is not finished):
  otherwise the first start would already have loaded the demo persona and "blank" could not be honest. It also **never runs again on a site the wizard
  finished**: a second additive migration column, `OnboardingOutcome` ("published" or "skipped"), is set by publish and skip and left empty by the backfill, so
  a restart cannot refill a blank site (review finding). Sites that existed before the wizard, unclaimable legacy installs and `Seed:Mode=Authoritative`
  seed as before on the first pass; legacy sites are pinned afterwards by the seeding marker (see "Seeding" in the Phase 4a notes). Skipping the wizard on a first run loads the demo content into empty tables, which restores what a new install showed before the wizard.
  The start-up step is `FirstRun.SeedAtStartupAsync`, tested by replaying it after blank, sample and skipped completions.
- **First-run publish replaces the placeholder persona** from the `Site` config (hero, metrics, About, links, phone, light photo) with a plain hero built
  from the owner's answers (title as eyebrow, name as headline, summary as lede) and the summary as the first About paragraph. A re-run changes only
  template, name, short name, title (and the role line when the title changed), email, location, summary, address, accent and photo.
- **Photo.** Uploads use `ImageProcessor` and `UploadStore`. A draft photo lives in a hidden draft area (no public URL) and is served to the owner only;
  publish copies it to a public file, then deletes the draft and the replaced upload; stale drafts are purged on later uploads. `/uploads` now serves
  flat files only (`UploadFileProvider`), because the physical provider's dot-prefix exclusion does not hide a file inside a dotted folder. Both theme
  photo fields are set, since the pages hide the dark photo in the light theme when no light photo exists; `ProfileEditor.SetPhotoAsync` keeps a light photo that
  equals the replaced one in step (replace or remove on the Photo page), and leaves a separately chosen light photo alone. There is no client-side crop: the admin policy
  allows no script, so the step is a server-rendered preview and the site shows a centred circle.
- **Draft preview** reuses `?preview=<key>` with `&draft=1`: same owner-session check, noindex, no-store, no analytics, no canonical. A wrapper around the
  profile provider returns the draft identity only when the middleware set it for that request after the session check; sitemap, CV and share image never
  go through the preview middleware. The preview shows identity, template, accent and photo; sample rows appear at publish.
- **Accent.** `theme.accents` in the manifest is the allow-list; the stored `AccentColor` is the key, and a key the template does not list is ignored at
  render. One `<style>` sets only `--c-accent` and `--c-accent-strong` (specificity raised above the theme blocks); nothing is emitted when unset, so
  software output is byte-identical (the parity snapshots are untouched). Contrast of every tone is tested against the template's own backgrounds.
- **Suggestions and thumbnails come from the manifest** (`heroSuggestions`, `preview.png` by fixed name through the catalog), validated strictly and
  described in the schema and the authoring guide. Suggested text is published as written if the owner keeps it, so it is written to stand alone.
- **Contact page.** Location is shown there and in Person markup only when set, and the "Online" card is hidden when there are no links (software output
  is unchanged because the demo persona has links).
- **Re-run** keeps an edited short name and role line unless the name or title changes; a renamed owner gets a new short name but the first-run hero headline stays
  until edited in `/admin/profile`. The review step's site address is prefilled from the request address, which behind a proxy may be an internal host (documented).
- **Owner decision: residual blank edge.** An install first started with no `Setup:Key` and no owner seeds the demo persona at that start; if the key is
  added later and the owner publishes "Start blank", those rows remain (blank only avoids adding rows). Documented in the new-user guide.
- **Rollback.** Do not roll `AddOnboardingOutcome` back on a live site: Down then Up drops the outcome, and the next restart would refill wizard-finished blank
  sites with demo content. The outcome is recorded on a first run only, so a re-run on a pre-wizard site leaves it empty.
- **Upgrade note.** `heroSuggestions` is a required manifest field: a custom manifest without it is skipped and the site falls back to the default template.
- **Not done / limits.** No crop. No per-step "back" without a full page load. Sample rows are not previewed before publish. Two simultaneous publishes are
  covered by the concurrency token and a unit-level test, not by a parallel HTTP test; the `Conflict` outcome path of `PublishAsync` itself is not exercised
  by a test.

### Phase 4: Content management UI (replaces seed editing)
Split so users are never left with content they cannot edit:
- **4a (release gate for the wizard):** Experience, Skills, Projects/Work, Certifications.
  List with reorder, create/edit/delete, slug generation, image upload for hero and
  screenshots, validation, unsaved-change warning. **Status: done** (merged, #36); notes below.
- **4b (split in two PRs):** **4b-1 merged (#43)** = Talks, Testimonials and Blog (Markdown with safe server-side preview, drafts); **4b-2 merged (#49)** = hero / metrics / About editing and
  section on/off and ordering. Status, notes and the 4b-2 brief are in "Phase 4b: status and hand-over" below.
- **4c:** JSON export/import of all content. This replaces hand-editing seed files and gives
  backup and portability. **Status: done** (merged, #50); notes, decisions and known gaps are in "Phase 4c: status and hand-over" below.
Wizard and 4a ship together; 4b and 4c follow.

Implementation notes for 4a (decisions worth reviewing):
- **Routes.** `/admin/content` (hub with counts), and per section `/admin/content/{experience|skills|projects|certifications}` (list, with the Move
  up / Move down POST handler), `/edit/{id?}` (create and edit), `/delete/{id}` (GET shows the confirmation, POST removes), plus
  `/admin/content/projects/images/{id}` for gallery images. All sit in the deny-by-default admin folder, every POST is antiforgery-protected and
  has a body limit, a GET never changes state; `AdminAccessTests` lists every route and `ContentSecurityTests` replays anonymous, no-token,
  stale-session and GET-with-handler requests against all of them and compares the whole content tables before and after.
- **Concurrency.** Each of the four tables gets a nullable `ConcurrencyStamp` (32 character GUID set by the app on every admin write, an EF
  concurrency token), not a SQL Server `rowversion`: like `SiteProfile.OnboardingCompletedAt` it works the same on SQL Server and on the SQLite the
  tests use, and existing rows simply have no stamp until their first edit. A stale form, a stale confirmation, a stale gallery page and a reorder that
  loses a race are all refused with a message that says nothing was saved; the owner's typing stays on the page. `Project.HeroImageAlt` is the other
  additive column (nullable); public pages use it only when set, so Software output is unchanged (the parity snapshots pass untouched).
- **Template-driven editors.** A new optional `editor` block in the manifest (schema, validator, schema-drift test, both shipped manifests, authoring
  guide) gives each section an `itemLabel` and per-field `label`, `hint` and `hidden`. `EditorFields` holds neutral fallback wording (a deliberate exception
  to "copy has no defaults": these are structural field names, and every profession word still comes from the manifest or `copy`; projects reuse the
  `copy.projects` headings and certification statuses reuse `copy.certifications`). Fields an entry cannot exist without can be relabelled, never hidden
  (validated). A hidden `screenshots` setting removes the Images link and makes the Images page and its posts refuse. A template that hides `current` can still end a role: saving an end date clears a stored current flag, otherwise the flag is kept. A hidden field is not drawn, not validated and not read from the post, and its stored value is untouched by every save (tested with a
  template carrying unique wording, in all four sections). Sensitive templates show `guidance` on the hub and every editor. A section the template does
  not use stays editable, with a note that the public site does not show it.
- **Ordering.** The existing `SortOrder` columns for positions (the list stamp below is the only new storage). Move up / Move down are POST buttons (named after their row, disabled at the ends,
  keyboard operable); a move renumbers the scope consecutively and writes only rows whose position changed, without restamping them (a form open for another row stays valid, while the update still checks the stamp it loaded, so a move over a concurrent edit of the same rows is refused). **List stamp** (replaces the earlier trade-off that two overlapping moves, or a move racing a skill group change, could leave a duplicate `SortOrder`): a small additive table `ListStamps(Section PK nvarchar(40), Stamp nvarchar(32) concurrency token)`, one row per section list, created on the section's first order change (a GET only reads it and shows `0` when there is no row). Every write that can change positions names the stamp it saw and replaces it in the same `SaveChanges`, so the update only matches that stamp (same mechanism as the row `ConcurrencyStamp`, works on SQL Server and SQLite) and an overlapping writer gets `DbUpdateConcurrencyException`, which `CommitAsync` turns into `SaveOutcome.Conflict`. Moves post the stamp the list page was loaded with (hidden `listStamp` field, read before the rows on GET) and are refused with the existing "The list was changed somewhere else, so it was not reordered. It is shown again as it is now." message if it is stale or missing. Creates (Experience insert-at-top; Projects, Certifications and Skills appends) and a Skill group change take the current stamp with `ContentEditor.BeginOrderChangeAsync(section)` **before** they read the positions: their result does not depend on what the editor saw, so a create form opened before a move stays valid, but any order change committed between that read and the commit makes the save a conflict (a new entry is shown its form again with its input and "The list changed while saving, so nothing was saved. Press Save again."; a skill group change shows the generic "nothing was saved" message). Ordinary edits that do not change the order (including a skill edit that keeps its group) and deletes do not touch the list stamp: a delete leaves a gap and renumbers nothing, so it cannot create a shared position, and a move that names a deleted row fails on that row's own stamp only if it has to rewrite that row; either way no two rows can end up in one position. Start-up seeding in `Seed:Mode=Authoritative` and the wizard's sample loading (empty tables only) also do not replace the list stamp: they run when no editor is in the middle of a write to those tables, they renumber from the seed files, and a move made from an older page then still applies to the new rows, which cannot create a shared position (harmless). One stamp per section list is deliberate (Skills order within a group, but a single stamp per section is simpler and only costs a refused move when two groups are reordered at the same moment). Order of calls matters: `GuardOrderAsync` throws if other changes are already staged, because creating the section's stamp row is its own save. 4b reuses this for Talks, Testimonials, Blog and section ordering by naming a section key (no schema change); tests: `ListOrderConcurrencyTests` runs real overlapping requests (a test hook runs a complete second request right before the first saves) and two `ContentEditor`s over one database, for two moves, move vs skill group change (both ways), move vs insert-at-top (both ways), two inserts, two group changes and two appends. Rows that shared a position before this existed are separated by the next move. Skills order within their group, like the public page and the CV. New entries are appended (Skills: end of their group), except Experience, where a new entry is **inserted at the top**: the admin list, the public page, the home page and the CV all order by `SortOrder` ascending, so the new row takes `min(SortOrder) - 1` (1 in an empty list) and no other row is written (their positions, stamps and the demo persona's order stay as they were, which keeps the Software output identical). Positions below 1 are tidied by the next move. Chosen over shifting every row up by one because that would rewrite every row (and race the row stamps) for no visible difference. **No drag and
  drop**: it needs script, the admin CSP allows none, and the buttons are the mandatory fallback; left out on purpose.
- **Unsaved-change warning** is `wwwroot/js/admin-unsaved.js`, loaded only by the edit forms. The admin CSP gains `script-src 'self'` on
  `/admin/content/{section}/edit` only (`AdminAuth.AllowsScript`); tests assert every other admin page still has no `script-src`, no
  `unsafe-inline`/`unsafe-eval`, and that no admin page carries an inline script or handler. The form works without the script. A form shown again after a refused save starts dirty, and the project Images page carries the warning too (same CSP scope, `AllowsScript`). Checked in Chromium for the skill edit form (prompt after an invalid re-render, none after a save or on an untouched form); the Images page script path is covered by markup tests only.
- **Validation** is server side (`FormCheck`, `ContentRules`): required fields, lengths (column maxima, plus caps on unbounded columns), plain text
  only (a tag, comment or declaration start is refused; a bare `<50ms` is allowed), control characters refused, address fields http/https only
  (a site-relative value is accepted only when it is exactly the one already stored, because older seeded entries use `/img/...`), enums from
  allow-lists, free-text dates (`2021`, `Mar 2021`, `2021-03`) parsed for order and for the future (earned certifications cannot be future-dated; the
  clock is `TimeProvider`). Skill names, certification names and role (company, title) must be unique case-insensitively, because the authoritative
  seeder keys on them, and a `|` is refused in a role's company or title because that key joins them with one (a value the row already has is kept as stored). Two simultaneous identical creates can still both pass the pre-check for certification names and roles (no unique index on those): a known gap. Skill names now have one (see "Skill names are unique in the database" below). No field of these four sections is Markdown (the public pages print project text as plain text), so `Md` is not involved.
- **Project addresses.** Generated from the title (accents folded, everything else a hyphen), numbered on collision, reserved words suffixed; typed
  addresses must be lower-case letters, digits and single hyphens and not reserved or taken; an edit keeps the current address exactly as stored (an unchanged legacy address is never re-validated) unless the owner types a
  different one (an emptied box keeps it too). A renamed or removed address answers the ordinary 404 (no redirect is kept). A unique-index violation
  from a race is mapped to the same friendly message, but only the pre-check path is covered by tests.
- **Images.** Cover image on the project form (replace / remove), gallery images one per request on the Images page (up to 12, description required,
  reorder, remove); all through `ImageProcessor` and `UploadStore`, so names are generated and the uploads folder stays flat. An upload saved for a save
  that fails is deleted again; a replaced, removed or deleted-with-its-project upload is deleted only if no other project or the profile photo still
  points at it, and addresses that are not generated `/uploads/...` names (the bundled images) are never touched. Alt text is required for any image
  the owner uploads (the cover's is `HeroImageAlt`, a gallery image's is its caption). Project and certification **proofs** are kept but not editable yet.
- **Seeding.** Nothing in the editors seeds. Because wizard-finished sites never seed at start-up, emptying every table stays empty across restarts
  (`ContentSeedingTests` replays `FirstRun.SeedAtStartupAsync` for blank, sample and skipped sites). A site that existed before the wizard is pinned by a
  nullable `SiteProfile.ContentSeededAt` (migration `AddContentSeededMarker`, additive, no backfill). Start-up records it with one conditional UPDATE only
  after the seeder has run over every table (`FirstRun.MarkContentSeededAsync`), and `ShouldDeferContentSeedAsync` defers once it is set (except
  `Seed:Mode=Authoritative`, which still seeds as configured). Why this marker and not "first admin content write": the first start-up pass is the event
  that defines "this site has been seeded", it needs no change in the editors (4b's new tables are covered automatically), and a legacy site whose owner
  never writes content needs no marker to behave as before. Ordering: the first pass behaves exactly as before for partly empty tables (IfEmpty fills only
  the empty ones); the marker is written after the pass, so a crash part-way, or a seed folder that is missing or a seed file that is present but cannot be read (the seeder reports whether every present file was read; a deleted individual file is an intentionally empty table and does not block the pin), leaves it null and the next start finishes the job; the migration does not
  backfill, so a site that never completed a pass is not pinned. A new install with no profile row yet (a development checkout, no `Setup:Key`) is marked
  by a second call in `Program` once the profile exists; a missing seed folder is not recorded as a pass. Unclaimable legacy installs go through the same
  path. Limits: a legacy site that emptied a table on the old version is refilled once at the first start after this upgrade (it cannot be told from
  one never seeded) and then stays empty; do not roll `AddContentSeededMarker` back on a live site (Down then Up clears the marker and the next start
  would refill emptied tables once). `LegacySeedPinTests` replays the start-up step after delete-all for legacy, published, skipped and Authoritative
  sites over every content table (add new tables to its list).
- **Known gaps.** The CV PDF of a project that has impact lines cannot be rendered on a host without the fonts it names (the "▸" glyph; the same limit the
  earlier tests note) (closed in Phase 6c), so the end-to-end test builds a project without impact lines for the PDF check. The editors have not been run against a real SQL
  Server (tests and the browser check use SQLite). Parallel requests from one client against the test host's single shared in-memory SQLite connection ended
  with the session rejected (probably the session check failing closed on a busy connection; not investigated further), so the tests issue requests one at a time.
- **For 4b / 4c.** 4b adds editors for blog posts, talks and testimonials, hero / metrics / About editing, and section on/off and ordering; the content
  pages, `ContentEditor`, `FormCheck`, the `editor` manifest block and the stamp pattern are reusable for those. 4c (JSON export and import) should
  export `ConcurrencyStamp`-free rows and decide how imported rows interact with the unique name and slug rules above.

### Phase 4b: status and hand-over (4b-1 merged in #43; 4b-2 merged in #49)
**Split.** 4b-1 = Talks, Testimonials and the Blog editors (this PR). 4b-2 = hero / metrics / About editing and section on/off + ordering (a later PR; **stages A and B done**). 4c (JSON
export / import) is untouched. Everything follows the 4a pattern: `ContentPageModel` / `ContentListModel` / `ContentDeleteModel`, `FormCheck`, `ContentEditor` (row stamp, list stamp,
`CommitAsync` -> `ProfileEditor.AfterContentCommitAsync`), the manifest `editor` block, `admin-unsaved.js`.

**Entity and field inventory (as it was before 4b).**

| Section | Entity | Fields | Public order | Notes |
|---|---|---|---|---|
| Talks | `Talk` | Title, Type (`Video`/`Talk`), YoutubeId, Event, Date (`DateOnly?`), Url, SortOrder | `Date` descending, then `SortOrder`, then `Id` | No image. YoutubeId goes into an iframe address. Seeder key: `Title`. |
| Testimonials | `Testimonial` | Quote, Author, AuthorTitle, SourceUrl, Relation, Featured, SortOrder | `SortOrder`, then `Id` | No image. Quote is escaped plain text. `Relation` and `Featured` are stored but shown nowhere. Seeder key: `Author` + first 40 characters of `Quote`. |
| Blog | `BlogPost` | Title, Slug, Description, Date, Tags, Draft, Cover, BodyMarkdown | `Date` descending, then `Id`; drafts hidden | Unique `Slug` index; no position column. Seeder key: `Slug`. |
| Hero / metrics / About | `SiteProfile` JSON columns | Hero (4 text), Metrics (value, unit, label), About (headline, paragraphs, value props, currently note, focus) | n/a | 4b-2 stage A (done) |
| Sections | `SiteProfile.Sections` JSON | Key, Label, Enabled, SortOrder | nav and home order | 4b-2 stage B (done) |

**Public surfaces each type feeds.** Talks: `/talks` only. Testimonials: the home page block (`Blocks/_Testimonials`). Blog: `/blog`, `/blog/{slug}`, `/sitemap.xml` (posts, with the date as
`lastmod`), `BlogPosting` + breadcrumb JSON-LD on the post page, the post's cover as its share image. Nothing else reads posts (no feed, no search, no tag pages, no related posts, no
home-page block, no per-post share image, not the CV); the repository filters drafts (`GetBlogPostsAsync`, `GetBlogPostAsync`), so every surface above is covered by two queries.

**Implementation notes for 4b-1.**
- **Routes.** `/admin/content/{talks|testimonials|blog}` (list), `/edit/{id?}`, `/delete/{id}`. Blog preview is `POST /admin/content/blog/edit/{id?}?handler=Preview` on the edit page (no new route, no script,
  nothing read from the database but the current cover, nothing written; the response is the edit page, so it carries the usual `no-store` / `noindex` headers and the form keeps what was typed).
- **Migrations (all additive, nullable, read in the generated SQL):** `AddTalkTestimonialStamps` (`ConcurrencyStamp` on `Talks` and `Testimonials`) and `AddBlogEditing` (`ConcurrencyStamp`
  and `CoverAlt nvarchar(300)` on `BlogPosts`). `IStampedContent` (Id + stamp) was split out of `IOrderedContent` so the blog, which has no position, can use the shared list / delete models.
- **Ordering.** Talks and Blog are ordered by date on the public pages, so their lists show that order and have **no Move buttons** (`CanReorder` false; a posted Move is refused and writes nothing; new
  talks append a tie-break position and take no list stamp). Testimonials append and move with the list stamp (section key `testimonials`). `Id` tie-breaks were added to the three public queries (ties were
  undefined before); the Testimonials one cannot be proven by a test on SQLite, which returns insertion order anyway.
- **Talks.** Title required (200); type from the enum allow-list with manifest wording (`typeVideo`, `typeTalk`); event 200; date as `yyyy-MM-dd`, month or year; YouTube field takes an 11 character id or a
  watch / youtu.be / embed / shorts link and stores the bare id (the public page only embeds a stored id of that shape); link http(s) only. Unique title, compared in memory with `OrdinalIgnoreCase` like the seeder.
- **Testimonials.** Quote required, plain text, 2000 (the column length); author 120; role 200; source link http(s). Unique author + first 40 characters of the quote (the seeder key).
- **Blog.** Title (200; **a duplicate title is not refused**, unlike Talks, because the seeder keys posts by slug: the slug gets a numeric suffix), slug (built from the title with `Slugs.From(title, "post")`, unique case-insensitively, reserved words and path tricks refused, an unchanged legacy slug never re-validated, an emptied
  box keeps it, a unique-index race shows the friendly message), description (plain, 300), date (`yyyy-MM-dd`, 1990 to 2100; a future date is allowed because the public page already shows it),
  tags (comma or line separated, up to 8, 30 characters, letters / digits / space and `. + # & _ -`), cover (image pipeline only, alt text required for an upload, replaced / removed / deleted files are removed
  only when no project, profile photo, post cover or post text still points at them), text (Markdown, 60 000 characters, no control characters), **Draft** (a new post starts as a draft; a post saved without
  the field stays a draft). Publishing is the Draft checkbox on the edit form; there is no list button (kept out on purpose: one path to publish).
- **Safe Markdown (`SafeMd`).** `Md.ToHtml` (raw HTML allowed) is gone; `SafeMd.ToHtml` is the only renderer and is used by the public post page **and** the preview. Markdig with `DisableHtml`, pipe tables, auto
  identifiers, auto links, emphasis extras, list extras, smarty pants and referral links (`rel="noopener nofollow ugc"`); no generic attributes, media links, math, diagrams, custom containers or footnotes. After parsing, every
  link, image and `<scheme:...>` autolink address is decided on the decoded value (control characters and whitespace removed, scheme lower-cased): relative, `http`, `https` (and `mailto` for links) pass; anything else is
  rendered as its text. **It changed no byte of the Software parity snapshots** (and none of the shipped posts' output): `SafeMdTests` renders every shipped post body with the old trusted pipeline and the safe one and requires identical HTML, and the parity
  snapshots pass untouched. That holds for the shipped posts only: an operator's own `blog.json` with links (now carrying `rel`) or raw HTML (now escaped) renders differently. Automatic heading ids are not prefixed, because that would change the bytes
  of the shipped posts (`<h2 id="the-symptom">`); a generated id can therefore equal a layout id (`main-content`, `theme-btn`): accepted, documented.
  `SafeMd` never throws (nested text and more than 200 headings fall back to the encoded text in a `<pre>`; the editor and preview refuse such text) and keeps renders by the hash of the text. `Seed:Mode=Authoritative` now copies `CoverAlt` too, and deletes browser-written posts that are not in `blog.json`, leaving their uploaded covers orphaned in storage. Known cost: a post cannot contain raw HTML, footnotes, definition lists or task lists any more (the shipped posts use none); say so to owners who ask.
- **Template wording.** `editor.talks`, `editor.testimonials`, `editor.blog` in the schema, `TemplateEditor`, `EditorFields`, the validator (required fields cannot be hidden: `title`; `quote`, `author`; `title`, `slug`, `date`,
  `body`, `draft`), both shipped manifests and the authoring guide. Healthcare keeps Talks and Blog off in the public template: the editors stay reachable with the "not shown" note and the guidance.
- **Tests.** `TalkEditorTests`, `TestimonialEditorTests`, `BlogEditorTests` (drafts on every surface, transitions with the cached sitemap, slug rules, covers and orphan cleanup, preview, XSS corpus on preview
  and public page, JSON-LD encoding, stamps), `TalkTestimonialTemplateTests`, `BlogTemplateTests`, `ContentSuiteEndToEndTests` (both templates, create -> public -> unpublish / delete), `SafeMdTests`,
  `BodyLimitCoverageTests` (reflection: every admin page model with a POST handler has `[BodyLimit]`), and the new routes in `AdminAccessTests`, `ContentSecurityTests`, `ContentAccessibilityTests`, `ContentSeedingTests`.
  The test host's save hook (`AdminApp.BeforeOrderedSave`) replays real overlapping requests for any stamped row.

**Known gaps / owner decisions.** `Testimonial.Relation` / `Featured` have no field (shown nowhere). No list-level publish button. Preview does not load external pictures (the admin CSP is `img-src 'self'`). The
preview and the public page are rendered by the same function but the preview sits in admin styles, not the site's Tailwind article styles. Raw HTML in posts is deliberately unsupported. Nothing has been run against a
real SQL Server (tests use SQLite; the SQL scripts were read). No browser check of the new pages was done.

#### Implementation notes for 4b-2 stage A (hero, metrics, About, profile stamp)
- **Routes.** `/admin/profile/hero`, `/admin/profile/metrics`, `/admin/profile/about` (one page model each under `Pages/Admin/Profile`, deriving from `ProfilePartModel`), linked from the dashboard and from `/admin/profile` with the
  template's words. The identity page (`/admin/profile`) **no longer edits** the hero, metrics or About text (`ProfileForm` lost those fields; its save leaves them untouched), so a field has exactly one editor. Every POST is antiforgery-protected with a
  `[BodyLimit]` (64 KB hero and metrics, 128 KB About, 256 KB identity), a GET only reads, the pages sit in the deny-by-default admin folder. Script: `AdminAuth.AllowsScript` now also allows `script-src 'self'` on exactly these three
  paths (for `admin-unsaved.js`); the identity page and the dashboard stay script-free. `_Field`, `_ErrorSummary` and `_Guidance` moved from `Pages/Admin/Content` to `Pages/Admin` so both folders share them; `FieldVm.For` is the one place a field is built.
- **Decision recorded: a profile stamp (D3 exception).** `SiteProfile.ConcurrencyStamp` (nullable `nvarchar(32)`, EF concurrency token, same shape as the content stamps). Written (replaced) by: the identity save, hero, metrics, About, a new photo, a template switch,
  the wizard's publish and `Seed:Mode=Authoritative`'s overwrite. **Not** replaced by the wizard's draft saves (the draft is not public), by the wizard's skip, or by content rows (they are other tables). A form posts the stamp it was loaded with (`Form.Stamp`, hidden);
  `ProfileEditor.UpdateAsync(apply, seenStamp)` names it as the original value, so the `UPDATE` only matches that stamp; a stale or missing stamp is `SaveOutcome.Conflict` with nothing written (a row that was never stamped matches an empty stamp once). The refusal
  re-draws the page with what was typed and "Nothing was saved." (focus on the alert). Writes that do not come from a form (photo, template) have no earlier copy to be stale against: they replace the stamp and, if another write lands between their read and write, start again from
  the stored row (up to three tries) instead of failing. A consequence worth knowing: after a photo change or a template switch, a hero / metrics / About form that was open is refused, because the profile did change. The migration SQL was read (one `ALTER TABLE [SiteProfiles] ADD [ConcurrencyStamp] nvarchar(32) NULL`); it was not run against SQL Server.
- **Wizard interplay.** (1) Draft saves used to be a tracked `SaveChanges` that a moved stamp would have made fail silently (the old "published in the meantime" path would then drop the answer); they are now one `ExecuteUpdate` of the draft column that still requires the
  wizard to be unfinished, so an answer is never lost to an unrelated edit. (2) Publish replaces the stamp. A form opened before a publish is refused after it (tested). (3) The first-run publish replaces the placeholder persona **per part** (hero, metrics, About) and only
  while that part still equals what the `Site` config supplied; a part the owner already edited is kept. Edits made before publishing are therefore not clobbered, and the publish is not clobbered by a stale form. The comparison needs `IOptions<SiteOptions>` in `OnboardingService`. A real HTTP overlap of publish and edit cannot be shown on the single shared in-memory SQLite connection of the tests
  (the publish transaction swallows the other request's write), so that direction is tested sequentially.
- **Manifest.** `editor.hero`, `editor.metrics`, `editor.about` (schema, `TemplateEditor`, `EditorFields`, `TemplateValidator`, drift test, both shipped manifests, authoring guide). Keys: hero `heading`, `eyebrow`, `headline`\*, `headlineAccent`, `lede`; metrics `heading`, `value`\*, `unit`, `label`;
  about `heading`, `headline`\*, `paragraphs`, `valueProps`, `valuePropTitle`, `valuePropBody`, `currentlyNote`, `focus` (\* cannot be hidden). `heading` (page title = label, line under it = hint) and `valuePropTitle`/`valuePropBody` are wording-only keys: new `EditorFieldInfo.WordingOnly`, which the validator refuses to hide.
  `itemLabel` names one row ("Add metric", "Metric 2", "Add card"). Every noun in a message (page title, save message, "changed somewhere else", "Metric 2 value is required", "Metric 3 added", limits, empty state) is built from these words; `EditorView.Heading` is the block's name. Neutral defaults live in `EditorFields`. The About editor shows the "not shown by your template" note when the template disables the About section; the hero and metrics are home blocks and never switched off.
  Software words them "Home page hero", "Headline metrics", "About page"; Healthcare "Home page introduction", "Key figures" (no unit), "About you", with no highlighted headline part, and its guidance on every page. A hidden field is not drawn, not validated, not read from the post and keeps its stored value; a hidden metric column follows its row (each row posts the position it had in the stored list as `Source`; an out of range, negative or repeated source borrows nothing).
- **Row editing without script.** Metrics (up to 8) and About cards (up to 6) have Move up / Move down / Remove / Add buttons. They are POST handlers (`?handler=Move|Remove|Add`) that return the page with the typed rows rearranged **and write nothing**; Save is what writes. The "Save" button is first in the form (so Enter in a text box saves) and is repeated at the end;
  the buttons are named after their row ("Move up: Metric 2"), the ends are disabled, a polite status region says what happened and "not saved yet", focus lands on the moved row's button (or the new row's first box, or "Add"), and the unsaved-changes warning starts on. Paragraphs and focus areas stay text areas (one blank-line separated paragraph, one line per focus area).
- **Validation.** `FormCheck` (plain text only: a `<` followed by a letter, `/`, `!` or `?` is refused; control characters refused; NUL is refused by the framework with 400), new `FormCheck.Paragraphs` and a `context` argument so a row's message says which row. Limits: hero fields 300 (lede 800); metric value 20, unit 20, label 80; About headline 300, paragraph 2000 (10), card title 120 and text 500, note 300, focus line 120 (30).
  Headline (hero and About) and the metric value are required. None of these fields is a link, so there is no URL rule to apply; the public pages print them through Razor's encoder as text (no `Html.Raw` on any of them), which the tests assert for a corpus of text that passes validation (`5 < 6 & 7 > 3`, quotes, entities, `javascript:...`, Razor and template syntax, Markdown).
- **Public surfaces.** The hero is read by the home page (both archetypes) and the share image (`/og.png` tagline); metrics by the home page; About by `/about`. The sitemap, JSON-LD, CV and its PDF do not read these fields, so they are unchanged by an edit (asserted), and the output cache is evicted by every save (asserted with the share image). The Software parity snapshots pass unedited.
- **Tests.** `ProfileStampTests` (stamp replaced by every kind of write, draft saves, photo overlapping an edit, stale / missing / forged stamps and real overlapping requests for the four forms, never-stamped rows), `ProfilePartEditorTests` (persistence, public follow, limits, row buttons, markup and control-character corpus on every text field, rendering corpus, first-run publish), `ProfilePartTemplateTests` (unique-word manifest: labels, hints, every message; hidden fields; hidden metric column; About disabled; both shipped manifests),
  `ProfileAccessibilityTests`, `ProfileEndToEndTests` (both templates on a blank wizard-finished site), the new routes in `AdminAccessTests`, `ContentSecurityTests` (anonymous, no token, stale session, GET never mutates with two rows or values per table, real stamps, body caps, script scope) and `BodyLimitCoverageTests`. `AdminApp.OverlapAsync` (the save hook now also fires for the profile row) is the shared way to overlap two real requests.
- **Mutations proven (scratch copy only).** Each of these was applied alone to a copy of the repository outside the working tree and the relevant tests run; every one was caught (no survivors): the owner check (an `[AllowAnonymous]` on the metrics page: `AdminAccessTests`, `ContentSecurityTests`), antiforgery (`[IgnoreAntiforgeryToken]` on the About page: the no-token replay and the editor tests), the stamp check (seen stamp ignored; stamp not replaced: 11 to 13 tests),
  hidden-field data loss (hero, metric column, About: `ProfilePartTemplateTests`), a repeated metric source, cache invalidation skipped after a save (16 tests), the URL scheme allow-list (on the identity page, the only page with links: `InvalidValues_AreRejected`), the markup rule switched off (13 tests), the first-run placeholder check always true, a draft save that replaces the stamp, `[BodyLimit]` removed, the photo / template retry removed,
  the script scope widened to the identity page, Move ignored and a row button that writes. Not applicable to stage A: "section disable not filtering a surface" (stage B).
- **Review fixes after stage A (each with a regression test; 11 further scratch-copy mutations, all caught).** (1) A wizard publish or skip that loses a race to a profile write is retried once while the wizard is unfinished; a second loss gives `PublishOutcome.Changed` / `SkipOutcome.Changed` with a truthful message (draft kept, setup still open), and a skip never flashes success unless it was recorded. (2) The first-run publish keeps topics, phone, WhatsApp, links, other emails and the light photo the owner edited (only values still equal to the `Site` config are cleared). (3) A photo or template write that loses three races, and an edit that races the creation of the profile row (duplicate key), end as a friendly refusal; the uploaded file is deleted; `SetPhotoAsync` returns `(Outcome, Previous)` and `SetTemplateAsync` returns the outcome. (4) The About headline is required only once the page has one (a freshly published site has none). (5) Template words are used as written: buttons say "Save <heading>" / "Add <item>", row messages read `Figure 2: "What it measures" is required.`, limits say "At most 8 rows in <heading>."; the content editors (4a / 4b-1) keep their older lower-cased phrasing. `WriteDraftAsync` now says callers must not re-read tracked state. Not changed: bidi and zero-width characters pass the control-character check (as in the content editors); the first-run placeholder comparison is per part against the current `Site` config.
- **Known gaps / owner decisions.** The migration and the new pages were not run against SQL Server (SQLite in tests; the SQL was read). No browser check of the new pages was done (markup and header tests only). The wizard's skip is guarded by the old token and the new stamp only through the completion time: a skip that loses a race with an edit logs and does nothing (unchanged behaviour). Requiring a headline means a wizard-published site (About headline empty) must enter one before it can save its About text; that is intentional (an empty page heading), say so to owners who ask.
  The identity page's own save wording ("Profile saved", the conflict message) still names "the profile", a product word. Metrics and cards are reordered by buttons and persisted by Save; there is no drag and drop for the same reason as in 4a.

#### Implementation notes for 4b-2 stage B (section settings)
- **Route.** `/admin/sections` (`Pages/Admin/Sections.cshtml`, `SectionsModel : ProfilePartModel`), linked from the dashboard and the admin menu. Same pattern as stage A: POST + antiforgery + `[BodyLimit(64 KB)]`, GET only reads, `admin-unsaved.js` allowed on exactly this path by `AdminAuth.AllowsScript`, polite status region, focus on the moved row or the error summary, Save first in the form, `admin.css` only. Move up / Move down are POST handlers that rearrange the typed rows on the page and write nothing; Save writes. `_RowButtons` moved to `Pages/Admin` and can leave out Remove.
- **What it can do.** Show / hide, rename and reorder the sections the **template lists** (`SectionRegistry` keys). It cannot add one: the posted list must be exactly the template's sections, each once (matched by key, never by position); a missing, repeated, unknown, empty, differently cased or path-like key refuses the whole post ("does not match your template any more, so nothing was saved"). Stored settings for keys the template does not list (left by another template or by hand) are carried over untouched on a save, and the resolver only ever applies settings to listed sections, so a stored `Shown: true` for an unlisted key shows nothing.
- **No migration.** `SiteProfile.Sections` is the existing JSON column; `SectionSetting` / `SectionOption` gain one nullable property, `Shown`. The EF model snapshot was edited by hand to match (`dotnet ef migrations has-pending-model-changes` says there are none), so `Migrate()` does not complain; there is no schema change. The existing `Enabled` flag keeps its older meaning (false hides; true is "no opinion" and can never switch on a section the template has off: the old `ASectionSetting_CannotEnableASectionTheTemplateDoesNotHave` test passes untouched). `Shown` is the owner's explicit choice from the new page.
- **What "on" persists (Healthcare defaults).** Only differences from the template in effect when the page is saved are stored: `Shown` only when the choice differs from the template's default for that section, a name only when it differs from the template's, the positions (all nine, 1-based) only when the order differs. Saving the page unchanged stores nothing (tested for both templates), so no default is frozen into the profile. Healthcare's Articles and Presentations show as off with a note; switching them on stores `Shown: true`, switching them back removes the entry. A choice survives a template switch (a switch writes nothing; tested both ways); saving the page under another template re-derives the differences against *that* template (documented in the new-user guide). Resolver rule: `enabled = required || (Shown ?? (template.enabled && Enabled != false))`; order = stored positions when present, otherwise the template's, with unpositioned sections after positioned ones in template order.
- **Rules.** Names: plain text through `FormCheck` (markup, control characters refused), at most 40 characters, empty or equal to the template's name means "use the template's", **unique case-insensitively** over the names the owner would end up with (switched off ones included; swapping two names is allowed). **At least one section that has its own page** must be on (testimonials is a home block and does not count; contact and the others do). **Required sections**: `required: true` on a manifest section (schema, validator: not with `enabled: false`) makes it always on, with no switch and a stored hide ignored; nothing in the engine needs any particular section (nav, home and routes all degrade through `IsEnabled`), so **no shipped template sets it** (owner decision below). Order only among the template's keys.
- **Surfaces checked (each follows a save at once, tested for both templates where it applies).** Navigation (desktop, mobile, the "Get in touch" button), the home page blocks (featured work, testimonials, credentials, recent roles, skills), `/sitemap.xml` (pages in the owner's order; project and post addresses follow their sections), JSON-LD (credentials only for an enabled certifications section; hidden pages have no breadcrumb because they 404), the CV page and PDF (`PortfolioContentService`), routes (`[SectionPage]` 404, still the site's styled not-found page), the "back to" links (use the owner's name). The robots file, the footer and the share image do not read sections. A relabel reaches the menu (the short label follows a custom name), the mobile menu and the "back to" links; page headings and titles come from the manifest's `copy`, not from section labels, so Software output with no stored settings is unchanged (parity snapshots pass without edits).
- **Ordering and the list stamp.** The order is the menu and sitemap order; blocks on the home page keep their fixed places. The `ListStamps` pattern is **not used**: a save replaces the whole `Sections` list as one value, guarded by the profile stamp the form carries (stage A), so there are no per-row writes that could leave two rows in one position; two overlapping saves conflict at the database (tested with real overlapping requests, the stored positions stay one consistent set). Adding a list stamp would only refuse a save for a reason the profile stamp already covers.
- **Manifest.** `editor.sections` (`heading`, `label`, `shown`, wording-only `locked` and `defaultOff`; `label` can be hidden, in which case stored names are kept; `shown` cannot), schema, validator, drift test, both shipped manifests, authoring guide. Every noun in a message comes from `itemLabel` or these words (tested with a unique-word manifest, including the duplicate, mismatch, at-least-one, conflict and flash messages).
- **Tests.** `SectionSettingsTests`, `SectionTemplateTests`, `SectionAccessibilityEndToEndTests` (both templates, blank wizard-finished site), the route in `AdminAccessTests`, `ContentSecurityTests` (anonymous, no token, stale session, GET never mutates with two stored settings, real stamps, body caps, script scope), `BodyLimitCoverageTests`, `TemplateManifestTests`.
- **Mutations proven (scratch copy only).** 22 mutations, each applied alone to a copy of the repository outside the working tree, the relevant tests run, every one caught (no survivors): navigation, `/sitemap.xml` (project pages, blog posts), the home blocks (featured work, testimonials), the route gate, JSON-LD credentials and the CV each no longer filtering a hidden section; reorder ignored; the seen stamp ignored; `[AllowAnonymous]` and `[IgnoreAntiforgeryToken]` on the page; cache invalidation skipped; a hidden name field losing stored names; the key check removed (a key the template lacks); the older `Enabled` flag able to switch a template-off section on; the at-least-one rule, the duplicate-name rule and the required flag removed; defaults frozen into the profile (`Shown` always stored); stored unknown keys dropped; the markup rule and the length cap off.
- **Follow-ups from the stage B review.** (1) A template switch is refused when it would leave no section in the menu (the stored choices on top of the new template's defaults), in the target template's words; the preview says so and also lists the sections a switch would show again. (2) The page keeps every earlier explicit choice (`Shown`, or the older `Enabled: false`) even when it now equals the template's default, so a hide cannot be undone by a later save plus a switch; a fresh site's unchanged save still stores nothing. A hide of a section that is off by default in the current template is not recorded (the owner never changed anything), so switching to a template where it is on shows it: the preview's "Shown again" list is the warning. (3) Names refuse Unicode format characters (category Cf: zero-width, bidi), locally to the sections page (the shared `FormCheck` is unchanged, a decision for the content editors). (4) A typed name must also differ from every other section's short menu name and from the fixed "CV" entry. (5) Known gaps: moving Contact or Testimonials has no menu effect (the rows say so, the buttons stay); renaming changes the menu and "back to" links only, not page headings, titles or breadcrumbs (they come from the template's copy); `Seed:Mode=Authoritative` also discards the section settings. (6) The dashboard uses section names as written and takes its word for a section from the manifest.
- **Browser pass follow-ups.** A metric now needs a label whenever the template shows the label field (the shipped config persona's metrics all have labels; the wizard's sample content adds no metrics); the blog preview area has padding and the shared 3 px focus ring; the stale-form message on the profile editors now says to copy what was typed before reloading. **Known gaps left as they are:** the empty home block text and the footer "ASP.NET Core · SQL Server · Plesk" on a blank Software site are existing Software output; Move / Add leave a POST-result address (a reload asks to resubmit); the order of messages in a validation summary follows the form; the content editors' conflict message is unchanged.
- **Second review round (stage B).** (1) The no-menu rule runs inside the template switch's write on every attempt (`SaveOutcome.Refused`, `SectionSettings.PlanSwitch`), so a sections save landing in the middle cannot defeat it (tested with the overlap hook), and the wizard's template step and publish apply the same plan. (2) **Rule chosen:** when the new template's defaults would leave no menu section, the menu sections that are on now are stored as explicit "on" choices and stay on (the flash says so); the switch is refused, in the target's words, only when nothing is on even now. This also answers the "already on but refused" trap: the Sections page cannot record an "on" for a section only the target has off, so the switch records it. (3) A hide stored for a section the template requires is carried over unchanged by a save. (4) Names: a joiner or non-joiner between letters, marks or symbols is allowed; a variation selector only right after a symbol or digit (emoji, keycap); other format characters (so tag characters and flag tag sequences), U+034F, Hangul and braille fillers, selectors anywhere else, and names with no visible base character (only marks, selectors or white space) are refused; names are compared with joiners removed (duplicate, short-name and CV rules). The template preview note is computed from the switch plan on a detached copy: it names the sections that would be kept on, or says the template cannot be switched to, and the preview tabs show the menu the switch would leave. (5) **Known gap / owner decision:** once an explicit choice is stored for a section it can never be reset to "follow the template" (no reset is built); the owner can still switch it either way.
- **Known gaps / owner decisions.** (1) No shipped template marks a section required: a Healthcare owner may hide Contact; say if either shipped template should lock one. (2) Order affects the menu and sitemap only, not the fixed order of the home page blocks or the CV. (3) Duplicate names are refused (not silently allowed) and compared without case. (4) Not run against SQL Server and no browser check (as for stage A). (5) 4c (JSON export / import) should export `Sections` (including `Shown` and unknown keys) with the profile and import it through `ProfileEditor.UpdateAsync` with the same key rules; imported settings for keys the template lacks must stay inert.

#### 4b-2 brief (stages A and B done; self-contained)
**Goal.** Let the owner edit the hero, metrics and About text, and switch sections on / off and reorder them, from the admin, in the template's words.
**Start from.** `Pages/Admin/Profile.cshtml(.cs)`, `Services/ProfileEditor.cs` and `ProfileForm.cs` (identity editing, `AfterCommitAsync` refreshes caches), `Data/Entities/SiteProfile.cs` (`Hero`, `Metrics`,
`About`, `Sections` are JSON-mapped owned types), `Services/SiteProfileMapper.cs`, `Services/SectionRegistry.cs`, `Services/TemplateDefinition.cs` + `TemplateView.cs` (how a template's sections, labels and `enabled` combine
with the profile's `Sections` overrides), `Services/TemplateCatalog.cs`/`TemplateValidator.cs`, the wizard (`OnboardingService`, `Pages/Admin/Welcome/*`, which already writes hero suggestions), and the 4a / 4b-1 editors as the
pattern (`Pages/Admin/Content/*`, `ContentEditor`, `FormCheck`, `EditorFields`, `admin-unsaved.js`, `AdminAuth.AllowsScript`).
**Requirements carried from the owner.**
- Public pages for the default Software template stay **byte-identical** (parity snapshots untouched); if a change would alter them, stop and report.
- **No migration unless proven necessary**: hero / metrics / about / sections already live in `SiteProfile` JSON columns. Profile edits today have no per-write stamp (`ProfileEditor` is last write wins);
  `OnboardingCompletedAt` is a concurrency token but only moves when the wizard publishes, so it cannot guard these edits. Recommended: one additive nullable `ConcurrencyStamp` column on `SiteProfiles`
  (replaced on every profile write, checked from the form like the content stamps; D3: no renames), justified because two tabs would otherwise overwrite each other. If the owner prefers no migration, keep last write wins and say so.
- **Hiding a section never deletes rows.** Turning a section off only hides its page, nav entry and home block; the entries stay and show again when it is turned on.
- Nav, `/sitemap.xml`, JSON-LD, the CV, routes (`[SectionPage]` 404s) and the home page blocks must all follow a save immediately (`ProfileEditor.AfterCommitAsync` already invalidates the provider version and the
  "Generated" output cache). Sections a template lists as `enabled: false` (Healthcare: Blog and Talks) default off; the owner may turn them on.
- Labels, hints and visibility come from the manifest (extend `editor` with `hero`, `metrics`, `about`, and the section settings page wording); never `if (templateKey == ...)`; no hardcoded nouns in messages.
- Everything admin: under `Pages/Admin`, `AdminPageModel`, POST + antiforgery + `[BodyLimit]` (the reflection test will fail otherwise), GET never mutates, concurrency (a stamp on the profile row; section order uses
  the list-stamp pattern with a section key such as `sections`, or the profile token), friendly conflict, plain-text validation (`FormCheck`), URL allow-lists, no inline script, first-party script only on edit routes via
  `AllowsScript`.
- Section rules to decide and test: required sections that cannot be turned off (e.g. About / Contact: check what the home page and nav need), at least one section on, order only among enabled / known keys
  (`SectionRegistry.IsKnown`), unknown keys in stored JSON tolerated.
**Tests to write.** Persist and public follow (nav, home, sitemap, JSON-LD, CV) for each edit; validation / injection corpus on every text field; row / profile stamp conflicts with real overlapping requests (the
`AdminApp.BeforeOrderedSave` hook); every new route in `AdminAccessTests` + `ContentSecurityTests` (anonymous, no token, stale session, GET-never-mutates, body caps); template-driven labels via a test manifest with
unique words including messages; hiding keeps rows; Healthcare defaults; Software snapshots unchanged; accessibility; CSP scoping.
**Mutations to prove (scratch copy only).** owner check, antiforgery, section disable not filtering a surface (nav, sitemap, home, route), reorder ignored, stamp check, hidden-field data loss, URL scheme allow-list,
cache invalidation.
**4c pointer.** JSON export / import of all content (backup, portability): export `ConcurrencyStamp`-free rows (and the profile, sections and uploads manifest), decide how imported rows interact with the unique keys
(talk title, testimonial author + quote start, blog slug, project slug, certification / skill name, role company + title) and with `Seed:Mode`; reuse `ContentEditor` for writes and `SafeMd` rules for imported posts.

### Phase 4c: status and hand-over (done, merged in #50)

**Goal.** One JSON file with all content: a backup, a way to move between sites and templates, and a replacement for hand-editing the seed files.

**Routes.** `/admin/transfer` (the page; `?handler=Preview` is the multipart post of the import form), `/admin/transfer/confirm` (POST with the preview's token; `?handler=Discard`; a GET only redirects back) and `/admin/transfer/export` (GET, the download).
All sit in the deny-by-default admin folder and derive `AdminPageModel`. Every POST is antiforgery-protected with a `[BodyLimit]` (preview: file cap + multipart overhead = 2 MB + 64 KB; confirm and discard: 16 KB; the export refuses any POST with a 405 and a 1 KB cap).
No page carries script (`AdminAuth.AllowsScript` is unchanged and none of these paths match it), the pages use `admin.css` only, and there is a dashboard tile and a link under the content hub's cards, both in the template's words.

**The file (`schemaVersion: 1`).** `schemaVersion`, `format` (`living-cv-export`), `exportedAt`, `profile`, `content`, `uploads`. `profile`: identity and contact fields, `photoUrl`/`photoUrlLight`, `templateKey`, `accentColor`, `hero`, `metrics`, `about` and `sections`
(every stored setting: `key`, `label`, `enabled`, `shown`, `sortOrder`, including keys no template lists). `content`: `experience`, `skills`, `projects` (links, gallery `screenshots`, `proofs`, `heroImageAlt`), `certifications` (`proofs`), `talks`, `testimonials` (`relation`, `featured`), `blog`
(drafts, `coverAlt`, `body`). `uploads`: each `/uploads/...` path the data uses, whether the file exists now, and where it is used (table, entry, field). Nothing carries a concurrency stamp, a list stamp or a database id (a test searches the file for every stamp value). Rows come out in the public order of
each list (ties by id; skills by group then position; talks and posts newest first), every field is written (null included, so an import can clear a field that was cleared), enums by name, indented, with relaxed JSON escaping (Markdown and non-Latin text stay readable; safe because the file is only sent as a
download with `nosniff`). Two exports of the same data are byte-identical apart from `exportedAt` (a test fixes the clock). An optional string that is empty is written as `null` (the editors store a cleared field as null; `ExportMap.Opt`), so a round trip is stable.

**Decisions (made with the orchestrator, then recorded here; the PR description lists them too).**
1. One file, no images. The manifest says what is referenced. An **image field** (photo, light photo, project cover, gallery picture, post cover) accepts only an existing `/uploads/<generated name>` file (flat folder, generated-name pattern, checked in the `UploadStore`) or a bundled `/img/...` or `/proofs/...` path. Anything else, **including any http(s) address**, is *dropped* with a warning, never stored.
   A dropped value is treated as absent, so it **never clears a stored image**: on an update the stored image and its description stay (the preview says "the image that is stored was kept"); a new row starts without one. Only a JSON `null` written in the file clears an optional image field. For a gallery, if any picture in the file's list cannot be kept the whole stored list is left as it is (replacing it would remove pictures); a new project gets the pictures that can be kept.
   Link fields and the certification badge keep the editors' rules (http(s), or a bundled path). Stored values of any kind still export. An import never writes or deletes a file (it also does not delete the files an update replaces: an orphan is harmless, and an import never removes anything). A post body that points at a missing `/uploads/` file is imported with a warning.
2. Export is a GET (no state change; `Cache-Control: no-store, no-cache`, `Content-Disposition: attachment`, `X-Content-Type-Options: nosniff`, `application/json`, no CORS headers; `SameSite=Strict` session cookie, so a cross-site request is anonymous and cannot read it). Tests prove a GET (with handlers and query strings) never changes the whole database, the profile row included (the profile is read without tracking; a profile row that was never stored is built from the `Site` config it would start from, cut to the column lengths, and the export saves nothing).
3. Merge only. Keys (case-insensitive, same rules the editors use): skill name, certification name, role company + title, project slug, post slug, talk title, testimonial author + first 40 characters of the quote. Match: update through the row's real stamp; no match: create. A project or post without a slug is matched by `Slugs.From(title)`, so the same file twice adds nothing.
   Within-file duplicates: first wins, the rest refused with the reason. Invalid rows are refused alone; confirm applies every valid row. Order comes from the file order (see below).
4. The profile is opt-in (a checkbox on the form) and applied by `ProfileEditor.UpdateAsync` under the stamp the preview recorded; if the profile changed since, none of it is applied and nothing is overwritten (no "overwrite anyway" this phase: owner decision below). It is applied whole or not at all.
   The template key must be an installed template (`TryGet`), otherwise the whole profile part is refused; sections apply only for keys the (resulting) template lists, through the sections page's own `SectionSettings.Validate`/`Build`; other keys are listed as inert, never stored and never switched on.
5. The preview is held server side (`ImportPlanStore`, a singleton): a random 128-bit token (hex), bound to the owner's sign-in (new claim `lcv:sid`, a random id per sign-in, plus the account stamp and sign-in time), single use, 10 minutes (the `TimeProvider`), one per session and four overall (a newer preview pushes the oldest out), bounded by the 2 MB file. The confirm post carries only the token: nothing in the plan is the file's raw text (it holds validated values and steps), and a test posts extra fields and proves they are ignored.
6. `Seed:Mode=Authoritative`: the page shows a notice (manifest wording, `editor.transfer.authoritative`); import still works; seeding is untouched.
7. Caps in one class, `TransferLimits`: file 2 MB (the body limit, the declared length and the bytes actually read), JSON depth 32, rows per table (100 roles, 500 skills, 200 work entries, 200 credentials, 300 talks, 200 testimonials, 300 posts), 40 section settings, 5,000 manifest entries, preview lifetime and count. A table over its cap refuses the whole file. Field limits are the editors' own.
8. A missing, non-integer, older or newer `schemaVersion` refuses the whole file with a message that says why; a `format` that is present and different is refused; unknown extra properties are ignored and counted (the count is reported, the names are not echoed).
9. Words: the manifest `editor` block gains `transfer` (wording-only keys, see the authoring guide; schema, `TemplateEditor`, `EditorFields.TransferFields`, the validator, the drift test and both shipped manifests; Software's public output is unchanged, the parity snapshots pass without edits). Everything else is named with the existing editors' words (section names, `itemLabel`s, field labels).
   A test manifest of unique words proves that the labels, the table captions and every message (field errors, duplicates, stale rows, collisions, the profile messages, the notice) come from the manifest.

**Implementation notes (choices with latitude).**
- **Where the code lives.** `Portfolio.Web/Transfer/`: `ExportDocument` (file shape and JSON options), `ExportService`, `ImportFileReader` (bytes to JSON), `TableSpec`/`TableSpecs` (one spec per table: key, rules, fingerprint), `RowReader` (typed reads with the editors' `FormCheck`), `ImportPlanner` (matching, verdicts, no writes),
  `ProfilePlanner`, `ImportPlan` (plan and report types), `ImportPlanStore`, `ImportApplier` (writes), `ImportService` (the two steps), `TransferLimits`, `ImportRules` (address and enum rules). Pages: `Pages/Admin/Transfer/{Index,Confirm,Export}`.
- **Validation reuses, it does not copy the editors' pages.** The editors' rules sit inside their page models, so the import has one `Fill` per table that calls the same `FormCheck` methods with the same limits (public constants of the page models where they exist, otherwise the numbers repeated). `ImportEditorParityTests` posts the same value to each
  editor and to the import and fails if they disagree about any of 24 limits, the list limits, dates, slugs, statuses and addresses: that is the guard against drift. `FormCheck` gained a constructor that takes a label function (for the profile identity, which has no editor view) and `Items` (entries of a JSON array, where a line break is refused rather than split);
  `ContentRules.IsTag` is the blog tag rule the blog editor now shares. The identity fields are checked by the identity form's own `[DataAnnotations]` (`ProfileForm`, `Validator.TryValidateObject`) plus the plain-text and control-character rules (stricter than the identity page, which accepts markup in a name: an imported name with a tag is refused; owner decision below).
- **Absent keeps, null clears.** A property the file does not mention leaves the stored value alone on an update (a new row needs its required fields); `null` clears an optional field. Lists (tags, links, gallery, metrics, paragraphs) are replaced as a whole when present. Sections are merged per key (a section the file does not mention keeps its stored setting).
  Every field in the file is applied whatever the template shows (the editors never write a field the template hides, but an import restores what the file says; the stored value of a hidden field is only overwritten by a file that names it).
- **Preview and apply never trust each other.** The apply re-reads the table: an update needs the stamp the preview saw (checked in memory, and by the database through `ContentEditor.Stamp`), a create is refused if its key now exists (and the unique project/post address index is mapped to the same refusal), and a profile needs its stamp. The write is row by row through `ContentEditor.CommitAsync(ct, refreshCaches: false)`
  (new optional parameter) with one `ProfileEditor.AfterContentCommitAsync` at the end, so the provider version moves once and the "Generated" cache is evicted once; a confirmed import runs to its end whatever the request does, so the report it gives is true. An unexpected error part way is caught per table: rows written stay, the failing row and the rest are reported as not imported ("stopped after N changes"), the caches are always refreshed, and the page answers normally.
- **Order.** (Review fix: the order step runs when a row was created, a skill changed group, or the file names two or more rows; a one-row file that only updates a field leaves the order alone. A new row's position is read under the list stamp, taken right before its commit, so an order change between that read and the first create's commit is a conflict, and a stamp is staged only when a create is actually committed. This guards the first created row only: see known gap 16.) The file's order sets `SortOrder` within each group (skills) or the whole list: rows the file names come first in its order, the rest follow in the order they had. A single new row is therefore placed first in its list: that matches the experience editor (new roles go to the top) and differs from the other editors, which append (documented, owner decision). It uses the existing list stamp (`BeginOrderChangeAsync` before the positions are read, rows written without a new row stamp, like a move), so an overlapping move or create makes the order step a conflict (the rows are written, the page says the order was not set).
  Nothing is written, and the list stamp is not replaced, when the order would not change. A file that only reorders is a change (the preview offers Apply). Talks and posts have no manual order.
- **Unchanged is decided by the export.** A matched row with the file's change applied to the planner's untracked copy is compared as its export JSON with the stored row's; equal means "already up to date", nothing is written (so its stamp does not move).
- **A garbled file is refused up front.** The parser reads strings lazily, so the reader validates UTF-8 and walks every string and property name once (half of a surrogate pair written as `\ud800` would otherwise surface as a 500 in the middle of a row; found by the hostile-file tests).
- **Hostile input.** Repeated property names (`AllowDuplicateProperties = false`), depth 32, comments and trailing commas refused, a UTF-8 BOM accepted and any other encoding refused, a file name shown reduced to its last segment without control characters, names and values echoed only through Razor's encoder, refusal messages that never quote the file.
- **Session binding needed a new claim.** The stamp and sign-in time alone are shared by two sign-ins in the same second, so `AdminAuth.CreatePrincipal` now adds `lcv:sid` (a random id). Existing cookies have none and share one key until they expire (12 hours at most).

**Tests (all in `tests/Portfolio.Web.Tests/Transfer` unless noted).** `ExportTests` (shape, no stamps or ids, order, determinism, manifest, headers, GET never mutates, anonymous and stale session, POST refused), `ImportFileReaderTests` (size, BOM, encodings, depth, repeated keys, versions, truncation, lone surrogates),
`ImportPlanningTests` (matching and duplicates for each of the seven keys, dry run compares every table and the profile before and after, caps for every table at and over, structure, unknown properties), `ImportValidationTests` (a corpus of tags, comments, declarations, control characters, address schemes, limits at and over, wrong types, SafeMd limits, images),
`ImportProfilePlanningTests` (opt-in, each identity rule, hero / metrics / About, template switch and refusal, accent, sections incl. invisible characters and the menu rule, export then plan finds nothing to do), `ImportApplyTests` (apply through the editors, stamps, order, nothing deleted, uploads folder unchanged, escaping on the public pages, profile through the editor, stale profile and rows, collisions, real overlapping requests through `AdminApp.BeforeOrderedSave` for a row, the profile and the order step, the token: once, expiry at the edge, other session, replaced, extra fields ignored, discard),
`TransferSecurityTests` (hostile files over HTTP, body limits, no script, encoding of names), `TransferTemplateTests` (unique-word manifest for the page, the preview, the result and every message; the notice; both shipped manifests), `TransferAccessibilityTests`, `TransferEndToEndTests` (both templates: export, empty every table and change the profile, import, the public pages are identical and the second export is identical; a blank site built from a file; software to healthcare with and without the profile; inert settings on a template that lacks the sections),
`ImportEditorParityTests`; and the new routes in `AdminAccessTests`, `ContentSecurityTests` (anonymous, no token, stale session, GET never mutates with two rows per table, script scope), `BodyLimitCoverageTests`, and `TemplateManifestTests` (the schema drift test now covers `editor.transfer`).

**Known gaps / owner decisions.**
1. No "overwrite anyway" for a profile that changed after the preview (the preview is simply made again). 2. An import of a profile can switch the template (the file's template, when installed); the preview says so. 3. Identity text is held to plain text on import, which is stricter than the identity page. 4. Images do not travel: restore `Uploads:Path` first, then import; a missing upload (or a web address in an image field) is dropped with a warning and leaves the stored image alone, so a web-hosted picture cannot be imported (re-add it in the editor). 5. Replaced uploads are not deleted by an import (an orphan file may be left).
6. The preview lists every row (up to the caps, about 1,800 rows at most), not a summary. 7. Validation rules are repeated from the editors (parity tests guard them); extracting the editors' rules into shared services is a refactor for later. 8. A project or post with no slug is keyed by the slug built from its title; two different titles that build the same slug in one file are treated as the same entry (the second is refused).
9. A title longer than the editors allow is refused rather than cut. 10. Export reads each table with its own query, not in one transaction, so a write landing in the middle of an export can give a file that mixes two moments (rare, harmless for a single owner).
11. `Testimonial.Relation` and `Featured` have no editor but are exported and imported (plain text, 200 characters for `relation`). 12. The preview token store is in memory: a restart or a second server instance forgets previews (the owner previews again). 13. Not run against a real SQL Server (SQLite in tests); no new migration, no schema change. 14. No browser check of the new pages (markup, header and CSP tests only).
15. No automation reads the page: there is no API; it is an owner page.
16. Only the first created row of a table is taken under the list stamp; later created rows use `++next` from the positions read once. An editor create committing between two import creates can therefore share a position until the order step renumbers, and if a second list change overlaps the order step the duplicate can remain (the page tells the owner to reorder). Alternative if it matters: take the stamp per created row, at the cost of one list-stamp change per row.

**What remains.** Phase 5 (more templates) and 6 (CV output per template) are untouched. The unique-index gap for names that the editors share (two simultaneous creates of one skill name) is still known; the import re-checks keys at confirm but has the same theoretical race. **Update:** the skill-name part is closed, see "Skill names are unique in the database" below. Certification names and roles (company + title) still have only the pre-check.

### Skill names are unique in the database (follow-up to 4c)
- **Index.** Migration `AddSkillNameUniqueIndex` (additive, no renames, D3): `Skills.NameKey`, a stored computed column `LOWER(LTRIM(RTRIM([Name])))` (a shadow property, nothing sets it), with a unique index `IX_Skills_NameKey`. The database now refuses two skills whose names match ignoring case and surrounding spaces, however the rows are written. The same expression runs on SQLite, so the tests exercise the same index.
- **Existing duplicates: the migration fails, it does not dedupe.** Before anything changes it stops with a message that lists the duplicated names (up to 20), inside the migration's transaction. Chosen because a delete cannot be undone, the copies may sit in different groups (which one to keep is the owner's call), and D3 says additive only. Cost: the site still starts (Program logs a failed migration) but the index is missing until the owner removes or renames the extra skills and restarts. The editors' pre-check has refused duplicates since Phase 4, so a database should only have them from the old race or hand edits.
- **Violation handling.** `ContentEditor.CommitAsync` already returned `SaveOutcome.Duplicate`; its check now is `SiteProfileProvider.IsDuplicateKey` (SQL Server 2627 / 2601, SQLite unique codes), now public. The skill editor shows the usual "You already have a skill called ..." message on the name field with the form kept; the importer refuses the row ("Another skill was added with the same name while the import was running ..."; the wording now uses the table's own key words instead of a fixed "address name").
- **Seed.** `Seed:Mode=Authoritative` with a seed file that repeats a skill name (ignoring case) now fails at the insert instead of storing both rows. The shipped seed has no such duplicate.
- **Known gaps.** Certification names and roles (company + title) still have only the pre-check. `LOWER` follows the provider: SQLite folds ASCII only, SQL Server folds Unicode by its collation. Run on SQLite only; the migration was not run against SQL Server (the generated script was read, see the PR notes).

### Phase 5: Remaining templates and archetypes
**Status: step 1 done** (gallery, Design & UX, Photography & Film; merged, #51). **Step 2 done** (results layout, Marketing & Content, Sales & Business Development; merged, #52). **Step 3 done** (Finance & Accounting on the results layout; merged, #53): this "step 3" is the third piece of work in the order they were done (step 2 left Finance as a preset on the results layout), not item 3 of the numbered list below. **Step 4 done** (Education on the Credentials layout; merged, #59): this is item 3 of the numbered list. **Step 5 done** (Data & Analytics and Product & Project Management on the Showcase layout, item 4 of the list; independent review done and its findings fixed; merged, #60). Every item of the list is therefore done. Notes are in "Phase 5 step 1" to "Phase 5 step 5" below.

Build one archetype per step, then the presets that use it:
1. Gallery layout, then Design & UX, Photography/Creative. **Done.**
2. Results layout, then Marketing, Sales, Finance. **Done** (Finance & Accounting was a preset only, see "Phase 5 step 3").
3. Credentials layout (already proven by Healthcare), then Education. **Done** (Education was a preset only, see "Phase 5 step 4").
4. Data & Analytics and Product/Project Management on the Showcase layout. **Done** (see "Phase 5 step 5").
Each template needs a preset, theme, starter content, thumbnail, and a11y/contrast check.

#### Phase 5 step 1: gallery archetype, Design & UX, Photography & Film (done, merged in #51)

**Scope.** One new layout archetype and two presets on it. No migration, no change to the Software or Healthcare public output (the Software parity snapshots pass unedited, and a before / after render of
13 Healthcare and Software routes was identical apart from asset fingerprints), no CSP change, no new script. `/cv`, `/cv.pdf` and `/og.png` keep the Software look (Phase 6).

**How the archetype is wired.**
- `Archetypes.Gallery` is in `Implemented`. Its layout lives in `Pages/Shared/Layouts/gallery/`: `_Home` (hero, headline metrics strip, featured work grid, skills strip, then the shared testimonials and contact blocks), `_Projects` (the full grid with the existing
  category filter hooks), `_ProjectDetail` (the case-study page) and `_WorkCard` (the card both grids share).
- **Dispatch.** `Projects.cshtml` and `ProjectDetail.cshtml` call `LayoutPartials.Find(archetype, "_Projects" | "_ProjectDetail")` through the view engine and render the partial when it exists, handing it a `ProjectsPage` / `ProjectPage` record
  (the data plus the breadcrumb and project JSON-LD the page already built, so structured data is not duplicated). Other archetypes have no such partial and fall through to the old markup, which is why their output did not move. The archetype name is
  checked against `Archetypes.Implemented` before it becomes part of a view name. There is no `if (templateKey == ...)` anywhere (a test greps the partials and the three pages).
- `IndexModel` loads skills for the home page when `Archetypes.ShowsSkillsOnHome(archetype)` (credentials and gallery).

**Design decisions.**
- **Card.** A cover that fills the card (`4/3` by default), then category, title, a two-line summary, up to three tool chips and a "Read ... →" cue built from the section's item label. The title link is stretched over the whole card, so there is one link per card
  and one tab stop. Headings are `h2` under the page title on the work page and `h3` under the home section heading. A card without a usable cover shows a plain tile with the title's initials (decorative, `aria-hidden`).
- **Images and alt text with the existing columns.** Cover = `Project.HeroImage`, alt = `Project.HeroImageAlt`, falling back to `copy.projects.imageAlt` with the title. Case-study pictures = `Project.Screenshots`; the caption is the alt text and the visible figcaption. Pictures open in the existing lightbox
  (`site.js`, unchanged). No new columns, no new tables.
- **Case-study page.** Back link, title, one line of role · client · period, summary, a wide cover, the outcomes (`Project.Impact`) as accent-ruled lines, the brief and process (`Problem`, `Approach`) beside a tools / links / proof aside, the picture gallery (first picture wide, captions shown), and a "next" link to the following piece
  (the first one wraps round). Every noun comes from the manifest (`copy.projects`, the projects section's label and item label).
- **Video decision (confirmed, wording corrected after review).** The gallery never plays media: no `<video>`, no `<iframe>`, no third-party script. There is no poster field. Film is a link in `Project.Links` with a still as the cover, so the cover is the only poster. A cover or gallery picture whose address is a video file is not drawn as an image
  or a player: on the card it shows the plain tile with a "Watch" link to the file, and the case-study page lists it among the links (its caption is the link text, else `copy.projects.watchVideo`), as a first-party link with `target="_blank" rel="noopener"`. An address that is not a site path or an http(s) address is never linked (`LayoutPartials.IsLinkable`).
  The entry itself is untouched, so the other layouts still play it. Talks (which embed a YouTube player when an id is stored) are off by default in both gallery templates and their `youtubeId` editor field is hidden.
- **Optional wording through data.** Five optional `copy` keys (`home.viewWork`, `home.allWork`, `projects.nextItem`, `projects.readItem`, `projects.watchVideo`) carry the layout's verbs, with `{work}` / `{item}` patterns and the previous English as the default, so neither Software nor Healthcare needed a change (schema, validator, drift test, both gallery manifests and a unique-word test were extended; a second test proves the defaults). "Download CV" and "LinkedIn" on the hero stay fixed words. **Fixed in the manifest hero wording change:** the gallery hero now reads `home.downloadCv` and `home.linkedIn`, and its filter chip `projects.filterAll`.
- **Review fixes.** The home page has a headline-metrics strip (hidden when there are none); the next-entry link no longer loads every project with its collections (`GetProjectLinksAsync`); the detail cover's alt fallback matches the card's; a blank caption or blank cover description falls back to the template's alt text; the visible caption is hidden from screen readers because the lightbox button's name already carries it; headings, summaries and grid items wrap long words (`break-words`, `min-w-0`).
- **Density and shape through data.** The gallery reads three optional theme variables with fallbacks, `--gallery-card-aspect` (`4/3`), `--gallery-card-min` (`17rem`, used as `repeat(auto-fit, minmax(min(100%, var), 1fr))`, so a few cards fill the row instead of leaving columns empty) and `--gallery-card-max` (`40rem`, the widest a card may be, so a single card is capped and centred). Design & UX sets none; Photography & Film sets `3/2` and `14rem` (a wider, denser grid) and leaves `--gallery-card-max` at its fallback.
  The stylesheet-coverage test learned that Tailwind writes a comma inside an arbitrary value as a hex escape (`\2c `).
- **Design & UX** (`design-ux`, profession "Product designer"). Work first; Talks off; item label "Case study"; skill groups Research, Interaction design, Visual design, Prototyping, Collaboration; a `guidance` note about client confidentiality (shown on the wizard card, review step and template page; it is not
  `sensitive`, so editors do not repeat it). Quiet neutral theme with a warm coral accent (light and dark both above 4.5:1; accents coral, violet, teal, gold), system fonts.
- **Photography & Film** (`photography-film`, profession "Photographer and filmmaker"). "Series" and "Entry" item labels; "commissions & credits", "craft & kit", "exhibitions & awards", "journal", "client notes", "enquiries"; Talks ("screenings & talks") off; skill groups Photography, Film, Post-production, Light and sound, Business;
  a `guidance` note about releases, permissions and credit. Darker gallery theme (near-black, gold accent, serif display face, square corners; accents gold, sky, rose, sage).
- **Starter content.** Invented personas ("Casey Marlowe", "Ivo Tennant"), five "(sample)" pieces each, fictional organisations, `example.org` links, a mix of featured and not, three with several pictures, one with a film link. Pictures are 11 generated SVG placeholders per template under `wwwroot/img/starter/<key>/` (about 23 KB and 44 KB in total); no downloads, no scripts, every cover
  has `heroImageAlt` and every picture a caption. Rules are in the authoring guide.
- Thumbnails are real screenshots (1200 x 800, dark mode, sample content) of the home page, taken with a headless browser from the rendered HTML.

**Surfaces checked for the new templates (data only).** Wizard template step, thumbnail and sample-content publish; the admin template preview and switch (nothing deleted; switching to the template and back restores the Software pages exactly; the no-menu rule keeps a section that is on, and refuses when nothing would be);
sections settings (order, hide, rename, switch on a section the template leaves off) with the menu, sitemap, structured data, routes and CV following; export from each template importing into the others and the other way round, and a hand-crafted file with section keys the target lacks leaving them inert; content editors, transfer and profile
editor wording from the manifest; a blank wizard-finished site end to end.

**Tests.** `GalleryArchetypeTests` and the flow tests (then `GalleryTemplateFlowTests`, since generalised to `ArchetypeTemplateFlowTests` in step 2), driven by `GalleryArchetypeTests.Keys` (add a key and every check runs for it); a unique-word manifest proves the labels and the empty-state, not-found and "next / read / all" wording are read from the manifest; accessibility (alt text, one `h1`, no skipped heading level, landmarks, skip link,
link names, reduced motion); no inline script, handler or player in the partials, and public response headers identical to Software's. Existing lists were extended (`TemplateManifestTests`, `OnboardingFlowTests`, the stylesheet test). Full suite after the review fixes: 2229 passed, 0 failed.

**Known gaps / owner decisions carried forward.**
1. The gallery's hero buttons keep "Download CV" and "LinkedIn" as fixed words, as the credentials layout does; "View ..." and "All ... →" are built from the section label. **Fixed in the manifest hero wording change:** fixed, see "Phase 5 step 2" gap 4.
2. Only the home, work and case-study pages differ by archetype. About, experience, skills, certifications, blog, talks and contact are shared pages in the template's wording, so a gallery site's About page is not image-led.
3. A video file used as a cover or picture is shown as a link, not played, in the gallery layout (the other layouts still play it); there is no poster field, so the cover image is the poster.
4. The grid uses auto-fit, so a few cards stretch to fill the row (capped by `--gallery-card-max`). An earlier auto-fill version left the right quarter empty for three cards.
5. The sample `/cv.pdf` cannot be produced on a host without the fonts the "▸" impact glyph needs (the Phase 4a known gap) (closed in Phase 6c); the tests check `/cv` for sample content and `/cv.pdf` on a blank site.
6. A project with no cover shows the initials tile even if it has pictures in its gallery (the first picture is not promoted to a cover). The gallery home has no GitHub button (the profile's GitHub link is shown only by the showcase layout and the contact page).
7. The starter pictures are abstract placeholders, not photographs; owners replace them in the project editor. SVGs are served as static files only; uploads stay raster (SVG upload is still refused).
8. Not run against a real SQL Server (no migration was added); no browser pass on the new admin pages. Screenshots were checked for the Design & UX home and case-study pages (light) and the Photography & Film home (dark) only.
9. Found in a real-browser pass and left alone because they are in the shared `site.js` that Software also uses (changing it would alter the Software page): the lightbox has no focus trap (Tab leaves the dialog; Escape and returning focus work), and the mobile menu ignores Escape. The lightbox caption can clip at 1280 x 900. **Fixed in `claude/public-a11y-edges`:** the lightbox traps Tab and the mobile menu closes on Escape (shared `site.js`); the caption clip is still open.
10. The Person JSON-LD on the home page carries `"knowsAbout":[]` when the profile has no topics. This is the shared `Index.cshtml` markup for every template, not gallery code: wizard-published sites of any template have no topics (sample content brings rows only, never profile text) while the Software demo takes its topics from the `Site` config.
11. Video items cannot be created in the admin: the editors only upload images (cover and gallery pictures), so a video file as a cover or picture comes from an imported file or older content; film links are added in the links field.
12. Carried from earlier phases and unchanged: no shipped template marks a section required; the CV ATS badge is still the committed demo report; per-template CV output is Phase 6. Resolved in Phase 6b: the public badge is gone; the owner's own score is at /admin/cv.

**What remains in Phase 5.** Education on the existing Credentials layout (a preset only, plus tests added to the Credentials checks); Data & Analytics and Product / Project Management on the existing Showcase layout (presets only).
The gallery work shows the pattern for the new Results archetype: partials plus the optional page overrides, `Archetypes.Implemented`, theme variables read with fallbacks, a keyed list in the tests, and a before / after render proving Software and Healthcare did not move.

#### Phase 5 step 2: results archetype, Marketing & Content, Sales & Business Development (done, merged in #52)

**Scope.** One new layout archetype and two presets on it. No migration, no change to the Software, Healthcare or gallery public output (the Software parity snapshots pass unedited, and a before / after render of 14 routes for Software, Healthcare, Design & UX and Photography & Film was identical apart from asset fingerprints, taken at the start, after the layout and after each preset), no CSP change, no new script. `/cv`, `/cv.pdf` and `/og.png` keep the Software look (Phase 6).

**How the archetype is wired.**
- `Archetypes.Results` is in `Implemented`. Its layout is `Pages/Shared/Layouts/results/`: `_Home`, `_Projects`, `_ProjectDetail` and `_ResultCard`. Dispatch is the one the gallery uses (`LayoutPartials.Find` by archetype, no template-key checks; a test greps the partials). Other archetypes still have no work-page partials, so their output did not move.
- `IndexModel` loads skills for the results home (`Archetypes.ShowsSkillsOnHome`) and the client names (`Archetypes.ShowsClientsOnHome`, `PortfolioContentService.GetProjectClientsAsync`).

**How the hero reads existing data (no new columns).**
- **Key figures** are `SiteProfile.Metrics` (the metrics editor's value, unit and label), set large as a band inside the hero under the buttons; the band is hidden when there are none. The metrics editor's value and unit hints are template wording.
- **Client names** are the distinct `Project.Org` values (case-insensitive, trimmed, blank ignored) in work order, drawn as plain text wordmarks with a decorative aria-hidden mark. Never a picture or a real logo (the owner has no place to upload one, and generated marks would imply a brand).
- **Result lines** are `Project.Impact`. `ImpactLine.Split` takes a leading figure (an optional sign or currency mark, up to eight digits, separators and a unit such as `%`, `k`, `M`, `B`, `x`, `pp`) and the rest; a line that does not start that way, or whose figure is longer than nine characters, is shown whole, so no text is ever dropped. The card shows the first non-blank line; the case-study page shows every line as a tile above the cover.
- **Rule kept:** every editor field a results template offers appears on the public site (a test writes a unique value into each project, testimonial and hero field and finds it on the pages). The project editor's `org` and `impact` hints tell the owner where the data lands.

**Design decisions.**
- **Card.** Cover (`16/10` by default), category, title (one stretched link, so one tab stop), client, the lead result (figure large, words beside it, in an accent-ruled block), a two-line summary, up to three tool chips and a "See ... →" cue built from the item label. No cover shows the initials tile (decorative, `aria-hidden`). Case-study page: back link, title, role · client · period, summary, result tiles, wide cover, the situation and how it was won beside a tools / links / proof aside, pictures in the existing lightbox, and a "next" link. Video is a link, never a player, exactly as in the gallery; Talks are off in both templates and `youtubeId` is hidden.
- **Optional wording through data.** Four new optional `copy` keys with English defaults, plain text and no placeholders: `home.downloadCv` ("Download CV"), `home.linkedIn` ("LinkedIn"), `home.clientsHeading` ("Worked with") and `projects.filterAll` ("All"); the layout also reads the gallery's five. Schema, validator token rules (`CopyText.AllowedTokens` lists them with no tokens), the drift test, both manifests and a unique-word test were extended, a second test proves the defaults, and a grep test fails if a fixed button word appears in a results partial. The decision from step 1 to leave "Download CV" and "LinkedIn" fixed on the gallery and credentials heroes stands; only the results layout reads them from copy. **Fixed in the manifest hero wording change:** the other layouts read them too (see gap 4 below).
- **Density and shape through data.** Four optional theme variables with fallbacks: `--results-card-aspect` (`16/10`), `--results-card-min` (`20rem`), `--results-card-max` (`40rem`) and `--results-band-min` (`11rem`). Marketing sets only the last (`12rem`); Sales sets `3/2`, `18rem` and `10rem`.
- **Marketing & Content** (`marketing-content`, profession "Marketing and content strategist"). Work first ("campaigns & writing", item label "Case study"); Talks off; skill groups Content strategy, Copywriting and editing, Channels, Analytics and SEO, Tools; a `guidance` note about figures and client names. Ink-blue theme with a magenta accent (accents magenta, amber, cyan, lime), system fonts, a slightly rounder display face.
- **Sales & Business Development** (`sales-bd`, profession "Sales and business development lead"). "deals & results", item label "Deal"; Talks off; skill groups Prospecting, Discovery and closing, Account management, Pipeline and forecasting, Tools; a `guidance` note about confidential revenue and quota figures. Navy theme with an emerald accent (accents green, blue, amber, violet), square corners, wider shallower cards.
- **Starter content.** Invented personas ("Dara Winslow", "Elias Brandt"), six "(sample)" entries each (three featured, some with pictures, at least one result line that starts with a figure and one that starts with a word), client names coined as single words ("Quillbarrow", "Brenvick": no industry word, place, "&" or company suffix, no "(fictional)" mark; honesty comes from the "(sample)" titles, the profile summary and the guidance note; a test enforces the shape), `example.org` links, 12 and 11 generated SVG placeholders under `wwwroot/img/starter/<key>/` (no text, no scripts, no downloads, every cover has alt text, every picture a caption).
- Thumbnails are real screenshots (1200 x 800, dark mode, sample content) of the home page, taken with a headless browser from the rendered HTML. Both themes keep every text and accent token at or above 4.5:1 on bg, surface and surface-2 in light and dark (asserted per results key as well as by the all-themes check).

**Surfaces checked for the new templates (data only).** The same set as step 1: wizard template step, thumbnail and sample publish; admin preview and switch (nothing deleted, switching back restores Software exactly, the no-menu rule); section settings with menu, sitemap, structured data and CV following; export from each template importing into every other and back, with unknown section keys left inert; editor and transfer wording from the manifest; a blank wizard-finished site end to end.

**Tests.** `ResultsArchetypeTests` (driven by `ResultsArchetypeTests.Keys`: blank, sample and full rendering, cards, case studies, the figure band, `ImpactLine`, every editor field showing, the client strip, hostile text and video, unique-word and default wording, optional copy keys, accessibility with regexes that fail if the aria-hidden decoration or landmarks are removed, theme variables and contrast, headers equal to Software's) and `ArchetypeTemplateFlowTests` (the former gallery flow tests, generalised and now run over the gallery and results keys; the gallery checks are as strict as before). Existing lists were extended (`TemplateManifestTests`, `OnboardingFlowTests` card and guidance counts, the stylesheet test). Full suite after stage 2: 2315 passed, 0 failed; the build stays at 16 warnings. **Review fixes (independent review, mutation-tested):** unsafe cover-video addresses are asserted never to reach an `href` / `src` on the card, work page and case study; the client strip is asserted to follow the work section; the unique-word test covers the links, approach and proof headings (and the static grep now covers all heading words); the editor-field test reads only the page's own content and also covers the hero fields; long unbroken titles and metric labels are asserted to wrap; client order is tested with out-of-order rows; `ImpactLine` no longer treats a bare year, a list number or "+38 % lift" as a figure, and its length boundary is tested. The starter client names were replaced with coined words (and the starter link paths renamed to match); the thumbnails were checked afterwards and are unchanged, because the client strip sits below the fold of the 1200 x 800 screenshot. The figure band no longer breaks a short value mid-way on a narrow screen (a clamped font size, tighter padding and tracking, with `break-words` kept as the last resort), and a unit parted from its figure by a space ("3.2 x", "38 pts", "$2.4 M") keeps the line whole.

**Known gaps / owner decisions carried forward.**
1. The validator's "has no layout yet" branch is kept, but no archetype in `Known` lacks a layout now, so it is untested until a new archetype name is added (the two assertions that used `results` for it were removed rather than faked).
2. Client names in the strip are coined single words with no "(fictional)" mark, so the strip itself does not say they are samples; the sample titles, summaries and guidance do. No trademark search was possible, so a coined name could still coincide with a real business; owners replace the names with their own clients.
3. Only the home, work and case-study pages differ by archetype. About, experience, skills, certifications, blog, talks and contact are shared pages in the template's wording.
4. "Download CV" and "LinkedIn" stay fixed words on the gallery and credentials heroes and "All" on the gallery's filter chip (only the results layout reads them from copy); these are Software-parity or step-1 decisions. **Fixed in the manifest hero wording change:** fixed. The showcase, credentials and gallery heroes read `home.downloadCv` and `home.linkedIn`, the showcase hero also `home.gitHub` (new), and the work filter's "All" chip reads `projects.filterAll` on every layout (the shared `/projects` page as well as the gallery's). A manifest that leaves the keys out renders the old words, so Software is unchanged (the parity snapshots pass unedited).
5. The lead figure on a card comes from the first impact line only; a first line such as "9 sites signed" shows "9" large. Owners control it by how they word the line. Only one lead result is shown per card.
6. The client strip comes from the `org` field only (not from Experience companies or testimonials), so a site with no client names has no strip.
7. Carried from earlier phases and unchanged: the lightbox has no focus trap and the mobile menu ignores Escape (shared `site.js`); **fixed in `claude/public-a11y-edges`**; `/cv.pdf` cannot be produced on a host without the fonts the "▸" glyph needs (closed in Phase 6c), so sample `/cv` is tested and `/cv.pdf` on a blank site; video items cannot be created in the admin; not run against a real SQL Server (no migration); no browser pass on the new admin pages; screenshots checked for the two home pages and one case study only; per-template CV output is Phase 6.

**What remains in Phase 5.** Education on the existing Credentials layout (a preset only, plus tests added to the Credentials checks); Data & Analytics and Product / Project Management on the existing Showcase layout (presets only). Finance & Accounting followed as a preset on the results layout (see "Phase 5 step 3").

#### Phase 5 step 3: Finance & Accounting on the results layout (done, merged in #53)

**Scope.** One preset on the existing results archetype: manifest, starter, theme, thumbnail, starter pictures, tests added to the existing keyed lists and docs. No C# change, no Razor change, no migration, no CSP change, no new script, no new copy key. `/cv`, `/cv.pdf` and `/og.png` keep the Software look (Phase 6). The Software, Healthcare, Gallery, Marketing and Sales public output did not change: a before / after render of 14 routes (home, about, experience, projects, one project, a missing project, skills, certifications, cv, contact, sitemap, blog, talks, one blog post) for each of those six templates, in two content modes (the demo seed switched to the template, and the template's own starter), taken from a clean `origin/develop` copy and again after the preset was added, was identical byte for byte after normalising asset fingerprints (168 pages), and the Software parity snapshots were not edited. The shared stylesheet is the one thing that changes for everyone: it gains the new theme's `[data-template="finance-accounting"]` rules, which no other template matches. The committed `wwwroot/css/app.css` is the LF build output that CI regenerates and compares (`git diff --exit-code` after a build); it differs from develop's file only by the three finance theme blocks (checked rule by rule: every other rule is develop's, in the same order). On Windows with `core.autocrlf=true` a local build writes a byte-different but equivalent file (two selector lists come out unmerged), which must not be committed: restore the committed file, or build from an LF export, before committing.

**How "CV-first" is expressed (existing mechanisms only).**
- **Section order = menu order.** `experience`, `certifications` (labelled "qualifications"), `projects` (labelled "selected engagements", short "engagements", item label "Engagement"), `skills` ("skills & systems"), `about`, `blog` ("notes"), `talks` (off), `testimonials` ("references"), `contact`. The menu, the sitemap and the owner's sections page follow it, so a visitor sees Experience and Qualifications before the work. A test asserts the order in the manifest and in the rendered menu.
- **Qualifications in structured data.** `seo.credentialsJsonLd: true` (already a manifest field, used by Healthcare) lists the *held* qualifications in the home page's Person markup; a course in progress or planned is not listed. A test checks both directions.
- **Words.** The home hero's second button reads "View my full CV" (`copy.home.downloadCv`), the work section is headed "Selected engagements" and "Engagements and the numbers behind them", the client strip is headed "Entities and clients supported" (`copy.home.clientsHeading`, so it suits someone in-house who supported group entities as well as outside parties) and the `/cv` section headings say "Professional experience", "Selected engagements" and "Qualifications". The desktop menu shows the short labels (experience, qualifications, engagements, skills, about, notes, cv) and the mobile menu the full ones (selected engagements, skills & systems, ...). The key figures stay the hero's centrepiece (days to close, forecast accuracy, savings, filings on time), so the Key figures editor stays meaningful.
- **Shape.** Theme variables `--results-card-aspect: 2/1` (a shallow cover, so the card is text-forward), `--results-card-min: 22rem` (wider cards, two per row on a desktop) and `--results-band-min: 10rem`; a test requires the ratio to be at least 2:1. Starter pictures keep their subject in the middle band so the crop never cuts them; the case-study page still shows the whole 16:10 picture.
- **Look.** Conservative: graphite dark (paper white in light), a muted steel-blue accent (accent choices blue, teal, bronze, burgundy), a serif display face with lining figures on Windows and macOS (Charter, then Cambria; Georgia and Times as fallbacks), modest corners. Every text and accent token is at least 4.5:1 on bg, surface and surface-2 in both modes (asserted per results key and by the all-themes check), and so are the four accent choices (`EveryAccentTone_KeepsBodyTextContrast_OnItsTemplateBackgrounds` now runs for every template in the catalog, not only Software and Healthcare; the lowest of all seven is Design & UX's coral in light mode at 4.61:1).
- **The limit hit.** The results home page has a fixed order (hero and key figures, clients, work, skills, references, contact), no experience or qualifications block, and its primary hero button is always the work link with the CV button beside it. The manifest cannot reorder blocks or swap the buttons, so on the *home page* the work is still the main body. Showing recent roles and qualifications there would be a results-layout change (like the credentials layout's recent roles) that would also move Marketing and Sales unless it were gated by a new manifest field. Listed as an owner decision below rather than forking the layout.

**The preset.** `finance-accounting`, profession "Finance and accounting professional". Skill groups Reporting and close, FP&A, Audit and controls, Tax and compliance, Systems. Item labels "Engagement" and "Note"; editor wording (Employer, Standards and systems, Client or organisation, The situation, What I did, Results, Qualification or membership, Awarding or professional body, Headline figures and the rest of the profile and transfer wording); a `guidance` note (only publish figures, employer and client names you may share; never publish confidential financial data such as unreleased results, client accounts, payroll or tax records), shown on the wizard card, review step and template page. It is not marked `sensitive`, as Marketing and Sales are not, so editors do not repeat it (owner decision below). Qualification status words: Qualified, Studying, Next up. Talks off with the YouTube field hidden; Blog on as "notes", like the other results presets: the menu lists every enabled section that owns a page (`TemplateView.NavLinks`), so "notes" is in the menu and its page says "Notes coming soon." until the owner writes a post (the same happens in Sales & Business Development's "insights" and Marketing & Content's "notes" with their sample content).

**Starter content.** Invented persona "Rhea Ashcombe" (an in-house finance manager with more than ten years in audit, reporting and finance leadership; the years are worded so they stay true as time passes), three employers marked "(fictional)" with no legal-form suffix ("Placeholder Assurance (fictional)" replaced "... LLP"), 17 skills in the five groups, six "(sample)" engagements for entities of a sample group (four featured; some first result lines start with a figure and some with a word; the close-time result is "44% shorter month-end close", nine working days down to five), coined single-word entity names ("Wexcombe", "Lorvane", "Pentriss", "Garrowick", "Sovrellan", "Duskmere"; the same shape rules as before are enforced, and now also reject a legal-form suffix such as Inc, Ltd, LLC, LLP, GmbH or PLC, apart or glued onto a name, on employers as well as on client names), five "(sample)" qualifications from invented "Example ..." bodies, two references, `example.org` links with neutral paths. Twelve generated SVG placeholders (about 20 KB in all) under `wwwroot/img/starter/finance-accounting/`: charts, a calendar, a ledger page and a timeline, with no text, no scripts and no downloads; every cover has alt text and every extra picture a caption. The thumbnail is a real 1200 x 800 dark-mode screenshot of the rendered home page (headless Chrome driven from a scratch script outside the repo).

**Surfaces checked for the new template (data only).** The keyed checks run for it unchanged: wizard card, thumbnail and sample publish; admin preview and switch (nothing deleted, back to Software restores it exactly); sections settings with the menu, sitemap, structured data and CV following; export and import in both directions with unknown section keys left inert; editor and transfer wording from the manifest; a blank wizard-finished site; blank, sample and full content rendering, hostile text, video links, wrapping, accessibility, headers equal to Software's.

**Tests.** `finance-accounting` was added to `ResultsArchetypeTests.Keys` (so every results check and every `ArchetypeTemplateFlowTests` check runs for it), to the `TemplateManifestTests` folder list and catalog order, and to the `OnboardingFlowTests` card (7) and guidance (6) counts. `TheStarterFigures_AreAllOnTheHome` became a theory over all results keys and looks for each value inside the figure band (so a short value such as "5" proves something). New guards: `FinanceAccounting_IsCvFirst_...` (the whole menu order in the manifest and in the rendered desktop nav with its short labels, the held-only credentials markup, the shallow-cover ratio); `NoLayoutPartialBlockOrWorkPage_NamesATemplate_ByKeyThemeOrProfession` (no layout partial, block or work page names a template by key, theme, profession or `Theme.Default`); `EveryResultsPreset_HidesTheTalksYouTubeField_...`; the legal-form suffix rule on starters; and the accent contrast test for every template in the catalog (with a test that the list equals the catalog). Each was mutation-tested in a scratch copy and caught: experience switched off, credentials markup off, tall cards, a course in progress counted as held, qualifications and engagements swapped, a menu short label changed, About moved ahead of Skills, a template-name comparison added to a results partial (`Theme.Default ==`, a quoted key alone, `Profession ==`), the YouTube field left visible, the figure values removed from the band, a teal light accent at 2.1:1, and "LLP", "Ltd", "Inc." and glued "WexcombeLLP" / "SampleDistributionLtd" names (the first run of the suffix mutants survived because a regex had been written with a control character instead of `\b`; it was fixed and all five were then caught). Full suite on an LF export of the branch (the way CI builds it): 2388 run, 2388 passed, 0 failed, 0 skipped; the build is 16 warnings. In the working tree on this Windows host (CRLF checkout) two tests also fail, `SoftwareParityTests.DemoPersona_RendersByteForByteLikeTheSnapshots` and `OnboardingAccessibilityAccentTests.WithNoAccentPicked_ThePublicPageHasNoAccentOverride`; they fail the same way on a clean `origin/develop` copy there and are an effect of the Windows line endings in the rendered pages, not a defect of this step (the 168-page before / after comparison above is the evidence that Software did not move).

**Real-browser pass.** After the review fixes (head `29272a0`) the template was exercised in a real browser: an LF export of the branch served by Kestrel on SQLite, system Chrome, at 390, 768 and 1280 px, light and dark. Passed: the wizard (the Finance card with its thumbnail, the guidance on the card and on the review step, publishing the sample content); the public home, a case study, projects, a missing project (404), about, experience, certifications, skills, `/cv`, contact, blog and the sitemap; switching between Finance and each of the six other templates and back with identical row counts every time (blog posts 0, certifications 5, experiences 3, projects 6, skills 17, talks 0, testimonials 2), Software's pages byte-identical on a second visit and Finance's identical after all the round trips; the sections editor (reorder, hide, rename, switching Talks on, the no-menu refusal, with the menu, sitemap and routes following); export and import across templates (merge only: a project missing from the file is not deleted; "also apply profile" switches the template by design and the preview says so); a project with a 78-character unbroken word and a 100-character organisation (no overflow at any width, light or dark); 11 pages at three widths in both themes with no horizontal overflow and no broken images; the 2:1 cards; the keyboard (skip link, one tab stop per card, visible focus, the mobile menu, the lightbox opening and Escape closing it with focus returned); and no console errors or failed requests apart from the intentional 404. Screenshots actually opened: the Finance card, the review step, the home page at 1280 px (light and dark), the hero at 1280 px (light) and 390 px (dark), a case study (light), projects and the missing-project page at 390 px (dark), certifications at 390 px (light), contact at 768 px (dark), the home page after the round trips, the key-figures band at 390, 768 and 1280 px (light), the long-word case study at 390 px (light), projects at 1280 px (light), the lightbox and the open mobile menu; the rest of the matrix was measured from the page's DOM, not looked at. The application code sends a Content-Security-Policy only on `/admin` and `/setup` responses (`AdminAuth.UsePrivateAreaHeaders`) and on uploaded files (`Program.cs`); the public pages get none from the app (no policy and no nonce in the repo's configuration, and `web.config` adds no headers), so violation reports for public pages could not occur in this pass, and a host-level header outside the repo was not examined. The admin pages did run under their own policy and the pass saw no console errors there. The commit that records this pass is markdown only: no code, stylesheet, manifest, starter or test changed after the pass.

**Known gaps / owner decisions carried forward.**
1. **Owner decision: home page order.** CV-first shows in the menu, the wording, the shallow cards and the structured data, but the results home page cannot lead with experience or qualifications. Option: a results-layout block of recent roles and held qualifications on the home page, off unless the manifest asks for it (a small `home` layout field), so Marketing and Sales stay as they are. Option: swap the hero's two buttons through a manifest field. Neither was done.
2. **Owner decision: `sensitive`.** Finance carries a guidance note but is not `sensitive`, like Marketing and Sales; marking it would repeat the note on every editor.
3. Entity and client names in the strip are coined single words with no "(fictional)" mark and no trademark or web search was possible, as in step 2; owners replace them. "Wexcombe" is also an English place name. Qualification bodies are invented "Example ..." names and employers are marked "(fictional)".
4. "Held" for the structured data means the stored status is Earned, as for Healthcare.
5. The starter pictures are abstract placeholders in the dark palette, so on the light theme the covers are dark panels; owners replace them in the project editor.
6. Only the home, work and case-study pages differ by archetype; About, experience, skills, qualifications, notes and contact are shared pages in the template's wording. `/cv`, `/cv.pdf` and `/og.png` are the Software look (Phase 6; `/og.png` closed in Phase 6d). The sample `/cv.pdf` needs the glyph fonts (a Phase 4a known gap) (closed in Phase 6c); `/cv` is tested.
7. **Owner decision: "Chartered Accountant qualification (sample)".** The sample uses a protected professional designation, following the Healthcare starter's precedent of naming real kinds of qualification with a "(sample)" mark; rename it if that is not wanted.
8. **Notes in the menu.** With the sample content the menu lists "notes" and its page is empty ("Notes coming soon."), as Sales & Business Development's "insights" and Marketing & Content's "notes" do. Turning the section off by default in all three, or hiding an enabled section that has no entries from the menu, would be a decision for all results presets.
9. **`/cv` is the target of "View my full CV" and is still the Software page.** It lists Experience, Skills, Engagements and then Qualifications last (a fixed order, not the menu's), and the HTML page prints the stored status word, "(InProgress)" or "(Planned)", instead of the manifest's wording ("Studying", "Next up"); the PDF uses the manifest's words. `Cv.cshtml` also has an inline `onclick="window.print()"` that predates this work and is shared by every template; none of it was changed. Phase 6.
10. The home page loads certifications only for the Person structured data (`seo.credentialsJsonLd`) and the results home page shows none.
11. **Hidden fields.** No test ties a manifest's hidden project field to the public output (a field hidden in the manifest but still drawn by the layout, such as `org`, or the inverse, would not be caught); the existing editor-field test uses a fixed list of fields. Deciding what a hidden field means for stored data the layout still draws is a design question for all presets, so no test was invented here.
12. Not run against a real SQL Server (no migration was added). Screenshots checked while building: the home page (dark and light, full length), a case study (dark), a 390 px wide full-page home (lazy pictures had not loaded in that capture) and a contact sheet of the 12 pictures; the real-browser pass above covers the rest.
13. **Owner decision: long values in the key figures band (shared results layout).** The metrics editor limits a value to 20 characters (`ProfileParts.MetricValueMax`), and the band sets the figure at a fixed size. A long value breaks mid-number or mid-word: at 390 px (about 29 px type) "£1,284,500,000.00" breaks as "£1,284,50" and "0,000.00", and a 20-character unbroken string takes three lines; at 768 px (60 px figures in a four-up grid, about 114 px a cell) a 17 to 20 character value takes six to eight lines; at 1280 px three to four lines. Short values ("$1.8M", "98%") and values with spaces wrap at the spaces, and nothing overflows the viewport. Finance is more exposed than Marketing and Sales because currency totals are long. Not changed here: the band is shared by all three, so any change moves their output, and a theme-only change to `--results-band-min` would only trade the problem for a ragged grid at 1280 px. Options: scale the figure type by value length or container width in the results layout (reviewed against Marketing and Sales), or a per-template font-size variable.
14. **About page after the wizard (shared, every template).** The wizard starts the About text with the summary only (`About.Headline` is null), and the shared About page then draws an empty `<h1>`; its eyebrow is the fixed word "About", so a renamed menu label does not carry into it. Not changed (Software parity).
15. **Certification count chips (shared, every template).** On `/certifications` the group counts use `opacity-60` text at 12 px, measured at 2.68:1 in light mode and 3.61:1 in dark. Not changed (Software parity).
16. `/cv.pdf` and `/og.png` answered 500 on the Windows host used for the pass (the generators' font setup; the same pre-existing gap as item 6 above) (closed in Phase 6c). Not changed by this work.
17. Minor shared-surface notes, none changed: the sample testimonial text names the persona in every template's starter (a pattern); the "also apply profile" import preview reads "The file has a details." for some source files (a noun mismatch in `ImportPlanner`); `/certifications` repeats the provider name in the group header and on each card; a custom section label is shown verbatim beside the lower-case default menu labels; the key figures band is empty on a wizard-published home until metrics are entered (by design).
18. **Not verified in the browser pass:** SQL Server and real migrations; a real uploaded profile photo; the other templates' figure bands and home pages beyond status and byte comparison; the content of `/cv.pdf` and `/og.png`; screen-reader output.

**What remains in Phase 5.** Education on the existing Credentials layout (a preset only, plus tests added to the Credentials checks); Data & Analytics and Product / Project Management on the existing Showcase layout (presets only).

#### Phase 5 step 4: Education on the Credentials layout (done, merged in #59)

**Scope.** One preset on the existing Credentials layout (the one Healthcare uses): manifest, starter, theme, thumbnail, four starter pictures, the committed stylesheet's three theme blocks, tests added to the existing keyed lists and docs. No C# change, no Razor change, no migration, no CSP change, no new script, no new copy key. `/cv`, `/cv.pdf` and `/og.png` keep the Software look (Phase 6). Design and plan: `docs/superpowers/specs/2026-11-19-education-template-design.md` and `docs/superpowers/plans/2026-11-19-education-template.md`.
Footprint under `src` against the Finance branch it is stacked on: 10 files, 477 insertions and 1 deletion (the theme file and its `@import` line, `template.json`, `starter.json`, `preview.png`, the four SVGs and one changed line of the committed stylesheet).
The Software, Healthcare, Gallery, Marketing, Sales and Finance public output did not change: a before / after render of 14 routes (home, about, experience, projects, one project, a missing project, skills, certifications, cv, contact, sitemap, blog, talks, one blog post) for each of those seven templates (Software, Healthcare, Design & UX, Photography & Film, Marketing & Content, Sales & Business Development, Finance & Accounting),
in two content modes (the demo seed switched to the template, and the template's own starter; Software in the seed mode only), taken from fresh LF exports of the base commit and of the branch head with an uncommitted scratch test, was identical: 182 pages (13 template and mode combinations at 14 routes), `diff -r` printed nothing. The Software parity snapshots were not edited.

**How "qualifications first" is expressed (existing mechanisms only).**
- **Section order = menu order.** `about`, `certifications` (labelled "teaching qualifications & registration", short "qualifications"), `experience` ("teaching experience", short "experience"), `skills` ("teaching skills", short "skills"), `projects` ("curriculum & initiatives", short "initiatives", item label "Initiative"), `testimonials` ("references"), `contact`. `blog` ("articles") and `talks` ("workshops") are off by default. Tests assert the order in the manifest and in the rendered menu.
- **Home page.** The Credentials layout's own home page: hero, then the qualifications strip (held, in progress and planned, each with its status word), then recent roles, skills, work, references and contact. No layout change was needed because that is already the Credentials order.
- **Qualifications in structured data.** `seo.credentialsJsonLd: true` lists the *held* qualifications in the home page's Person markup; one in progress or planned is not listed. A test checks both directions.
- **Words.** Every noun comes from the manifest (`copy`, section labels, `editor` hints), covering every key the Healthcare manifest sets, so no Software or Healthcare wording falls through. The work section is "Curriculum & initiatives" and an entry is an "Initiative"; the `/projects` lead reads "Initiatives led or contributed to: ..." (a first draft said "Projects", found in the browser pass and fixed in `e71ca2c`).

**The preset.** `education`, name "Education", profession "School teacher", archetype `credentials`, `sensitive: true`. Skill groups Teaching and learning, Curriculum and assessment, Pastoral and inclusion, Technology, Languages. Qualification status words: Current, In progress, Planned.
- **Guidance.** "Never publish pupil-identifiable information: ..." (names, photographs, work samples that carry a name, behaviour, attendance, special educational needs or safeguarding details, anything that could identify a pupil, family or colleague; check the school's and employer's policies first). Shown on the wizard card, the review step and the template page, and, because the template is `sensitive`, repeated on every editor, as Healthcare does for patients. The experience, project, workshop, reference, article, home introduction, key figures, About and transfer hints also say never to include pupil information.
- **Theme.** An ink-green dark mode (the default, as for every template) and a warm cream light mode, a deep green accent, four accent choices (green, terracotta, blue, gold), a Charter-led serif display face with the system sans for everything else, modest corners. Distinct from Healthcare's blue. The three theme blocks are in `Styles/themes/education.css`. Every text and accent token is held to 4.5:1 on bg, surface and surface-2 in light and dark, including the four accent choices (the existing theme contrast and accent contrast tests run for it).
- **Talks.** Off, and the `youtubeId` field is hidden, as no layout plays video for it.
- **Thumbnail.** A real 1200 x 800 dark-mode screenshot of the published home page, taken in a real browser from a site published through the wizard with the sample content, where the owner details entered in the wizard were set to the invented starter persona (Taylor Ashdown, with the starter's "Sample profile (fictional)" summary), so the hero is marked as sample. `preview.png` is 56,500 bytes.

**Starter content.** Invented persona "Taylor Ashdown" (a primary school teacher; neutral pronouns), three schools marked "(fictional)" with no legal-form suffix, 17 skills in the five groups, three "(sample)" initiatives (Reading for pleasure programme, Mathematics mastery pilot, Outdoor learning day; two featured), six qualifications from invented "Example ..." bodies (four held, one in progress, one planned), two references, `example.org` links. Four generated SVG placeholders under `wwwroot/img/starter/education/` (the first initiative has two pictures; no text, no scripts, no downloads; every cover has alt text and every extra picture a caption). No pupil data of any kind; a heuristic test rejects "pupil", "student", "child" or "learner" followed by a capitalised name. After publishing the sample content the dashboard said: 3 experience, 17 skills, 3 projects, 6 certifications, 2 testimonials.

**Surfaces checked for the new template (data only).** The keyed checks run for it unchanged: wizard card, thumbnail, guidance and sample publish; admin preview and switch (nothing deleted, switching to Software and back restores the pages exactly); sections settings with the menu, sitemap, structured data and CV following; export and import across templates with unknown section keys left inert; editor and transfer wording from the manifest; a blank wizard-finished site; blank, sample and full content rendering, empty states, a missing initiative, and a long title.

**Tests.** `CredentialsArchetypeTests` is now a keyed class, `Keys = ["healthcare", "education"]`, with a `Wordings` table per key. The six Healthcare-named checks that lived in `TemplateRenderingTests` (every route, disabled sections, project images, meta descriptions, a missing item, an empty site) moved into it as theories with Healthcare's strings carried over unchanged, and `ArchetypeTemplateFlowTests` now runs over the gallery, results and Credentials keys (its card marker and "next" link are archetype-aware, because the Credentials layout has no work-page partials). Education's `Wordings` entry has a `Foreign` pattern (clinical, patient, nurse, healthcare, hospital, ward words) that must not appear on its pages. New guards: the held-only credentials markup in both directions (and that the starters keep both an in-progress and a planned qualification), the guidance on every editor of a `sensitive` Credentials template, Talks' YouTube field hidden, starter shape (fictional marks, no legal-form suffix, bundled pictures only, no named pupil by a heuristic, no script, text, image element or web address inside a picture), the Education section order and menu order, and a distinct theme. Existing lists were extended (`TemplateManifestTests` folder list and catalog order, `OnboardingFlowTests` card and guidance counts); the existing theme contrast and accent contrast tests already ran for every template on disk and so covered it.
- **Full suite** on an LF export of `b8a9392` (the way CI builds it): `Failed: 2, Passed: 2424, Skipped: 0, Total: 2426` (8 m 22 s). The base commit passed 2388, so the branch adds 38 passing tests. **Build warnings:** 14 lines contain "warning", six of them unique, all NU1902 or NU1903 for `System.Security.Cryptography.Pkcs 9.0.11` (one pair each for Data, Web and Web.Tests) and the rest repeats of those; no compiler warnings. The earlier count of 16 was taken a different way, so the two are not directly comparable, but nothing new appeared.
- **The two failures** are the two that already fail on this Windows host on the Finance base commit and on a clean copy of that commit: `OnboardingAccessibilityAccentTests.WithNoAccentPicked_ThePublicPageHasNoAccentOverride` and `SoftwareParityTests.DemoPersona_RendersByteForByteLikeTheSnapshots`. The rendered pages contain CRLF on this machine even from an LF export (the cause is in how Razor renders here, not in the checkout, so an LF export does not avoid them), and the tests expect LF. They were re-run on a fresh LF export of the base commit and failed the same way (`Failed: 2, Passed: 1` of 3). They presumably pass in Linux CI; that was not run here. Nothing was changed for them.
- **After that run** three small commits followed and were checked with focused runs only, not the full suite: `49e2453` (two assertions in one test, no new test; 119 passed across the Credentials, onboarding-manifest and flow tests), `27999ba` (neutral pronouns and a consistent role in the starter; the same 119 passed) and `e71ca2c` (the projects lead; 144 passed across the Credentials, manifest and onboarding-manifest tests). The full suite was not repeated on the final head.
- **Mutation testing** (12 mutants in a fresh export, each reverted and the files compared byte for byte afterwards; 11 caught first time). Caught: `credentialsJsonLd` off; certifications and experience swapped (manifest order and menu order both fail); `sensitive` off; a light accent lowered to 1.76:1 (theme contrast); a light accent choice lowered to 1.67:1; a "Ltd" suffix on a school; a named pupil in a summary; the word "patient" added to the home page's contact line (the `Foreign` guard); the YouTube field made visible; a `<text>` element in a picture; the guidance wording weakened (three tests fail). **Mutant 2 survived:** changing the in-progress qualification to Earned in the starter. The held-only test derives its expectation from the starter, so the page and the test agreed (a data change against a code guard); the real defect it stood for, the page listing an in-progress course as held, was caught by a supplementary mutant on `Index.cshtml`, and a mutant that left no non-held item was caught. The test was then strengthened in `49e2453` (it now asserts the starter keeps both an in-progress and a planned qualification) and the same mutant re-run: caught.
- **Stylesheet.** Committed `wwwroot/css/app.css` is the previous committed file plus exactly the three Education theme blocks (863 bytes, 39,520 bytes in all), nothing else changed; see the gap below for why this is not tool output. `ThemeStylesheetTests` passed (8) when run against it.

**Real-browser pass.** After the starter fix (head `27999ba`; the one-line lead fix `e71ca2c` came after it and was not re-viewed in a browser) the template was exercised in a real browser: an LF export of the branch served by Kestrel on a scratch LocalDB database, headless Chrome, at 390 (emulated mobile), 768 and 1280 px, light and dark; the owner claimed through `/setup`, the wizard run with the Education card and the sample content published. Passed: the wizard card with its thumbnail and the guidance on the card and the review step; publish; the public home, about, experience, qualifications, projects, one initiative, a missing initiative (404, "Initiative not found"), skills, `/cv`, contact and the sitemap; `/blog` and `/talks` (both 404 with an identical body); the Template page preview and switch; the sections editor (reorder, rename, hide, Workshops on, the no-menu refusal, with menu, sitemap and routes following); export and import (an Education export, a switch to Software, an import with the profile ticked that switched back to Education; a second export identical to the first apart from the timestamp); the guidance on the wizard card, review step, Template page, content hub, Sections page, Transfer page and every editor (14 of 14 URLs); the home order (hero, qualifications strip of six cards with Current, In progress and Planned badges, experience, skills, initiatives, references, contact); the Person markup (`hasCredential` has exactly the four held qualifications, and neither the in-progress nor the planned one); the pictures (three starter SVGs on `/projects` at three widths in both themes, none broken, the lightbox opening on click and Escape closing it with focus returned, at 390 in both themes and at 1280); the keyboard order and a visible focus outline; contrast measured on the home page (badges, org and year, nav and eyebrow all above 4.5:1); no horizontal overflow and no broken images at the three widths in both themes. Switching to Software and back kept the counts (3 experience, 17 skills, 3 projects, 6 certifications, 0 talks, 2 testimonials) and the twelve Education pages and the Software pages hashed identically before and after.
- **Looked at (screenshots opened):** the wizard's template step at 1280 dark and a downscaled full-page capture of the card list; the review step at 1280 dark; the home page at 1280 dark and light (full page, downscaled) and the top at 1280 dark; the qualifications page at 1280 dark and 390 light; one initiative with pictures at 1280 dark (hero picture only); the home hero at 390 dark and the open mobile menu; the lightbox at 390 dark and light; the skip link focused at 1280 dark; and the admin Template, Sections (with the refusal) and Workshops pages. Some screenshots taken while the page was scrolled came back blank and were not counted.
- **Only measured, not looked at:** everything at 768 px; the overflow and broken-image checks on all public pages at all widths and themes; the third starter picture (Outdoor learning day) and its page; the 1280 lightbox; contrast ratios; the guidance text on the editors (text match); the round-trip equality (curl hashes); the Person markup, sitemap and Transfer preview and apply (text). No console message was captured on the 390 and 768 public passes, but the 1280 public pass was not logged and the tool does not capture network "Failed to load resource" lines (resource status was read from `performance` entries on the 768 and admin 390 passes only).
- **The one finding specific to this change** was the "Projects led or contributed to" lead on `/projects` (the template's noun is "Initiative"); fixed in `e71ca2c`, a one-string change, checked by focused tests only. The ten findings in the shared code are below and were not changed.

**Known gaps / owner decisions carried forward.**
Found in the browser pass in code every template shares (shared, unchanged: changing them would move Software and the other templates):
1. **Hero and contact words (shared).** The Credentials hero's "Download CV" (home) and the contact page's "Download CV" are fixed words, as is the hero's "LinkedIn" button (it was absent in this pass only because the wizard set no LinkedIn link). Only the results layout reads them from copy. **Fixed in the manifest hero wording change:** fixed. The Credentials hero reads `home.downloadCv` and `home.linkedIn`, and the contact page's button reads the new `contact.downloadCv` (default "Download CV"). Education and Healthcare keep the default button words (applicants in those fields say "CV") and set `projects.filterAll` to "All areas", because their filter says "by area".
2. **Empty About heading (shared).** `/about` has an empty `<h1>` and no body after the wizard (the wizard leaves `About.Headline` null), at every width; the same as item 14 of step 3. **Fixed:** the heading fallback was already in Phase 7 (the "About" label is the h1); `claude/public-a11y-edges` adds the template's `copy.about.empty` line when the About text, cards, photo and notes are all empty.
3. **Mobile menu and Escape (shared).** At 390 px the menu stays open after Escape (`aria-expanded` stays `true`); the same `site.js` gap as in steps 1 and 2. **Fixed in `claude/public-a11y-edges`.**
4. **`/cv` panel and status words (shared).** `/cv` shows a public "Rules 80/100" scoring panel (confirmed signed out), and the signed-in qualifications list prints the stored status words "(Earned)", "(InProgress)" and "(Planned)" instead of the manifest's "Current", "In progress" and "Planned".
5. **404 bodies (shared).** `/nope`, `/talks/x` and `/certifications/x` answer 404 with an empty body, while `/blog/x` and the hidden `/blog` and `/talks` return the branded "Page not found" page. **Fixed in `claude/public-a11y-edges`:** every unknown public GET/HEAD address now gets the branded page with 404; `/admin`, `/setup`, `/uploads`, `/health`, addresses with a file extension and non-GET requests keep the plain empty 404.
6. **Section settings are per site (shared).** Rename, hide and Workshops-on belong to the site, not to the template: after renaming Experience to "Classroom" and switching to Software, the import preview still called that section "Classroom (3 in the file)". Probably by design.
7. **Sections page copy (shared).** The intro says "Saves apply at once" while the Move up and Move down message says "It is not saved until you save", and the refusal reads `Keep at least one "Page" switched on that appears in the menu.`
8. **Import confirm wording (shared).** After an import that switched the template back to Education, the confirm page still used the previous template's wording ("Backup and portability"); the next page load was correct.
9. **No eyebrow on the skills block (shared).** The Credentials home skills section has a heading but no small eyebrow label, unlike its neighbours (no eyebrow key exists in any layout's `_Home.cshtml`).
10. **Skip link focus (shared).** Tab then Enter on the skip link scrolls to `#main-content`, but `document.activeElement` stays `BODY` (`main` has no `tabindex`). The lightbox focus trap was not tested here (in steps 1 to 3 it was found missing). **Fixed in `claude/public-a11y-edges`:** `main` has `tabindex="-1"` (and `focus:outline-none`); the lightbox trap is fixed too.

Specific to this change or this step:
11. **Only the home page differs by archetype for Credentials.** The Credentials layout has no work-page partials, so the work list, an initiative's page, About, experience, skills, qualifications, contact and the rest are the shared pages in the template's wording (an initiative's page is the shared markup, not a layout of its own).
12. **`/cv`, `/cv.pdf` and `/og.png` are still the Software look (Phase 6; `/og.png` closed in Phase 6d).** The `/cv` rules panel shows the committed demo ATS report (`Seed/ats-report.json`), which is why it said "4 experience entries" for a 3-entry site and "Only 29% of highlight/impact lines are quantified": it describes the demo persona, not the Education starter. Resolved in Phase 6b: the public badge is gone; the owner's own score is at /admin/cv. The sample `/cv.pdf` needs the glyph fonts the "▸" impact mark uses (the Phase 4a known gap) (closed in Phase 6c) and was not part of the Education browser pass.
13. **The starter qualification bodies are invented "Example ..." names** ("Example Teaching Council", "Example University College", "Example Local Authority", "Example First Aid Training", "Example Institute of Education"), and four of the six titles carry "(sample)" (the safeguarding and first aid ones do not). Owners replace them with their own. "Qualified Teacher registration (sample)" and "Bachelor of Education (sample)" name real kinds of qualification with a "(sample)" mark, the same precedent as the Finance note in step 3 (item 7).
14. **Owner decision: `sensitive`.** Education is `sensitive` (guidance repeated on every editor), as Healthcare is, and unlike Marketing, Sales and Finance, which show the note on the wizard card, review step and template page only.
15. **Held means Earned.** For the structured data a qualification is held when its stored status is Earned, as for Healthcare.
16. **The committed stylesheet can only be confirmed by CI.** `wwwroot/css/app.css` is one minified line. A Windows build cannot reproduce CI's output byte for byte, so the committed file was made as the previous committed file plus exactly the three Education rule blocks, spliced in where the build puts them (before the Finance block), not copied from a local build; a build of an LF export on this machine differs from the committed file in two unrelated minifier merges (`.article code,.article pre` and `.text-bg,.text-muted`) that also appear for commits that predate Education and for one already regenerated for CI, and in one line-ending byte; no Education rule is among the differences. Only CI's `git diff --exit-code` after a build can confirm the file. If it fails, replace the file with the CI output and review the diff.
17. **Two tests fail on this Windows host and also fail on the base commit:** `OnboardingAccessibilityAccentTests.WithNoAccentPicked_ThePublicPageHasNoAccentOverride` and `SoftwareParityTests.DemoPersona_RendersByteForByteLikeTheSnapshots` (CRLF in the rendered pages against LF expectations; see Tests). Not run in Linux CI from here.
18. **Not run against a real SQL Server.** No migration was added. The browser pass used a scratch LocalDB database; nothing new was exercised on a hosted SQL Server.
19. **Not walked in the browser:** the Appearance admin page; the direction "export from Software and import into Education" (the pass exported Education, switched to Software and imported there, which switched back to Education); 768 px beyond measurements; the lightbox focus trap; the console on the 1280 public pass. Screenshots are listed above; everything else was measured.
20. **The starter pictures are generated placeholders**, not photographs; owners replace them in the project editor. SVGs are served as static files only; uploads stay raster.
21. Carried from earlier phases and unchanged: no shipped template marks a section required; per-template CV output is Phase 6.

**What remains in Phase 5.** Nothing: Education (this step, item 3) and the showcase presets (step 5, item 4) were the last items of the list.

#### Phase 5 step 5: Data & Analytics and Product & Project Management on the showcase layout (done, review findings fixed)

**Scope.** Two data-only presets on the existing Showcase layout, the one Software & IT uses: keys `data-analytics` and `product-management`. No C# change, no Razor change, no migration, no CSP change, no new script, no new copy key. `/cv`, `/cv.pdf` and `/og.png` keep the Software look (Phase 6). Design: `docs/superpowers/specs/2026-11-19-showcase-templates-design.md`; plan: `docs/superpowers/plans/2026-11-19-showcase-templates.md`. Branch `feature/phase-5e-showcase-templates`, based on `develop`. It is independent of the Education pull request ("Phase 5 step 4"): both edit the same shared lists (`TemplateManifestTests`, `OnboardingFlowTests`, `ArchetypeTemplateFlowTests`), the README, this file and the one-line `wwwroot/css/app.css`, so whichever merges second needs those merged by hand and the stylesheet rebuilt.

**What shipped.** For each: a manifest (Data & Analytics: projects, item "Analysis", tools & methods, notes; Product & Project Management: shipped work, item "Release", skills & methods, writing), fictional starter content, a theme (teal on deep blue-green; amber on warm charcoal) with four accent choices, seven generated SVG pictures and a real thumbnail. Talks are off and the `youtubeId` field is hidden. Neither is `sensitive`; the editors warn against client data, personal data and confidential roadmaps. `ShowcaseArchetypeTests.Keys` holds both keys and the admin flows in `ArchetypeTemplateFlowTests` run for them.

**Verified.**
1. Full suite, run twice. Before the branch was rebased onto `develop` (with the admin redesign), on an LF export: 2430 tests, 2428 passed. After the rebase, on an LF export of the branch tip: 2705 tests executed, 2703 passed. The two failures in both runs, `SoftwareParityTests.DemoPersona_RendersByteForByteLikeTheSnapshots` and `OnboardingAccessibilityAccentTests.WithNoAccentPicked_ThePublicPageHasNoAccentOverride`, fail identically on the parent commit in the same setup: on Windows the Razor output carries CRLF, so an LF export does not cure them (CI runs on Linux). The post-rebase run excluded `ImageProcessorTests` (34 tests): that class crashes the test host on the machine used, even when run alone, and this change does not touch the uploads code, so those tests have no verdict from this run. All of `ShowcaseArchetypeTests` (24), the 14 `ArchetypeTemplateFlowTests` cases for the two new keys, `OnboardingFlowTests`, `TemplateManifestTests`, `TemplatePickerBuilderTests` and the three picker and wizard classes passed.
2. Before and after render of 14 routes (home, about, experience, work list, a case study, skills, certifications, blog, a post, talks, contact, CV, a missing case study and the sitemap) for Software, Healthcare, Design & UX, Photography & Film, Marketing, Sales and Finance, on `develop` and on the branch: all 196 normalised files (bodies and status codes) are identical. This proves the markup of the existing templates is unchanged; the stylesheet differs only by the two new theme rule sets.
3. Mutation tests, each caught by the test meant for it: a dropped copy string, swapped sections, a washed-out accent, talks switched on, a legal suffix on a client name, the YouTube field un-hidden, Software wording in the copy; and after the review, a real-sounding employer name and the word "patient" in a sample quote.
4. Independent `quality-reviewer` pass over the branch's changes (before the rebase): no change to `src/` beyond data, theme CSS and the stylesheet import; the generated `app.css` differs by exactly the two new theme rule sets; all SVGs are inert; contrast passes (closest pair 4.54:1). Its findings (employer names that read like real organisations, org-name shape rules, no rendered-wording test, headers on two pages only, two assertions that could not fail, spec wording) were fixed or recorded.
5. Real-browser pass on a running site (LocalDB, throwaway databases, since dropped), done on the branch as it was before the admin redesign (the new wizard and shared template picker are covered by their own tests, which pass with the new keys, but were not driven in a browser for this change): the setup wizard offers all nine templates, pre-fills each template's title and summary and shows its four accent choices; publishing sample content works for both; every public page of both templates returns 200 with one `h1`, no skipped heading level and no missing `alt`; `/talks` is 404 and absent from the sitemap; no horizontal overflow at 390 or 768 px (Product & Project Management: home, projects, case study, CV at 390; home and projects at 768. Data & Analytics: home, projects, case study, certifications at 390; home and projects at 768); keyboard order and a visible accent-coloured focus outline on desktop (Product & Project Management); the admin sections, hero, transfer and project editors in the template's words; a valid export; switching to Software restores its base look and wording with every row kept, and switching on to Data & Analytics works. Light mode of Product & Project Management was looked at once.

**Known gaps.**
- The Showcase hero's "LinkedIn", "GitHub" and "Download CV" buttons and its waveform backdrop are fixed in the layout and shared with Software; making them manifest wording is a separate change, as it was for the results layout. **Fixed in the manifest hero wording change:** the three buttons are `home.linkedIn`, `home.gitHub` and `home.downloadCv`; the waveform backdrop is still fixed. The contact call-to-action block and the footer still print "LinkedIn" and "GitHub" as fixed words: still a gap.
- **Manifest hero wording: what was run and looked at.** Release build with `-p:TailwindRequired=true` was warning-clean and left `wwwroot/css/app.css` unchanged (no class changed). The full `dotnet test` run on the code (before three test-only edits) had 3091 of 3098 passing; the 7 failures were the "does not inherit Software wording" tests, which regex-matched the new empty `GitHub` property name and now strip unset keys first. After that fix the Software parity snapshots (unedited), the new `HeroWordingTests` and those seven tests were rerun and pass (34 of 34); the full suite was not rerun after that edit. With the Razor changes stashed, 11 of the new tests fail, so they do catch the old markup. Chromium: the real app's Software home, contact and work pages at 1280 and 375 px had the default button words and no console errors (I viewed one screenshot, the 1280 px home; the rest I read as text). Education and Healthcare pages were rendered by the test host and saved as static HTML with the real stylesheet (so no CSP header and no scripts were in play): the button texts of home, work and contact were read at both widths, the "All areas" chip measured 75 px wide with no overflow, and I viewed the 375 px Education work page and the 1280 px Healthcare home. **Not looked at:** the gallery, results and showcase layouts with an overridden word in a browser (checked in rendered HTML by tests only; a long override such as a full sentence was not tried), any page against SQL Server (not available here), and `/projects` of the real app (it had no projects, so no chip showed).
- Not done: a test of the rendered public menu order (only the manifest order and the admin rows are asserted); round trips with every template other than Software; keyboard and light-mode passes for Data & Analytics; SQL Server (no migration); screen-reader output.
- A starter certification may not carry a `credentialUrl` (a shipped-template test forbids an address there), so the starters list none.
- The starter cover pictures are dark tiles in light mode as well.
- The default hero titles ("Data Analyst", "Product Manager") do not cover data scientists or project managers, as with Software and Healthcare.

**What remains in Phase 5.** Nothing: Education (step 4, item 3) is merged and this step covers item 4, the last item of the list.

#### Phase 6a: CV output per template (done, merged in #61)

Spec: `docs/superpowers/specs/2026-11-22-cv-output-per-template-design.md`. Plan: `docs/superpowers/plans/2026-11-24-cv-output-per-template.md`.
Branch `feature/phase-6a-cv-per-template`. The second half of Phase 6 (ATS score computed on save) is Phase 6b.

**What shipped.** `copy.cv.order` and `copy.cv.accent` in the manifest (validated, in the schema, set by all ten templates); `CvData.SectionOrder`
and `CvData.Accent`; `/cv` and `/cv.pdf` loop over the order and the PDF uses the accent. The accent is the owner's picked option's `light.strong`,
else `copy.cv.accent`, else `#1D4ED8`. The HTML now prints the template's certification status words; both renderers print headings as the
manifest wrote them. Authoring rules: `docs/template-authoring-guide.md`, "CV output".

| Template | Order after the summary | Accent |
|---|---|---|
| software | experience, skills, projects, certifications | #1D4ED8 |
| data-analytics | experience, projects, skills, certifications | #115e59 |
| product-management | experience, projects, skills, certifications | #92400e |
| design-ux | projects, experience, skills, certifications | #92320e |
| photography-film | projects, experience, skills, certifications | #6b4608 |
| marketing-content | projects, experience, skills, certifications | #9d174d |
| sales-bd | projects, experience, skills, certifications | #065f46 |
| finance-accounting | experience, certifications, projects, skills | #15375c |
| healthcare | certifications, experience, skills, projects | #115e59 |
| education | certifications, experience, skills, projects | #124e31 |

**Changes to Software.** One snapshot line: `tests/Portfolio.Web.Tests/Snapshots/software/cv.html` prints "(In progress)" where it printed
"(InProgress)". Every other page is byte-identical (proved by diffing renders against the parent commit, because `SoftwareParityTests` itself
fails on a CRLF host). The Software PDF's headings change case ("EXPERIENCE" becomes "Experience"), because the PDF no longer upper-cases them
and now agrees with the HTML.

**Mutation checks** (an LF export of `HEAD` in a scratch copy, one change at a time, the named test run on its own, the file restored after each):

| # | Mutation | Test that failed | Result |
|---|---|---|---|
| 1 | `ValidateCv`: drop the `CvSections.IsKnown` condition | `CvManifestTests.Validator_RejectsASectionKeyTheCvCannotShow` | failed as required |
| 2 | `ValidateCv`: drop the repeated-key branch | `CvManifestTests.Validator_RejectsARepeatedKey_AndABlankEntry` | failed as required |
| 3 | `ValidateCv`: drop the accent hex check | `CvManifestTests.Validator_RejectsAnAccentThatIsNotSixDigitHex` (7 of 7 cases) | failed as required |
| 4 | `BuildCvDataAsync`: do not filter the order by `IsEnabled` | `CvDataTests.ADisabledSection_IsLeftOutOfTheOrder_AndTheRestKeepTheirPlaces` | failed as required |
| 5 | `CvAccent`: the template's accent wins over the pick | `CvDataTests.APickedAccent_GivesItsLightStrongTone_ForEveryOptionOfEveryTemplate` (9 of 9 templates) | failed as required |
| 6 | `CvAccent`: drop the `IsHex` guard on the picked tone | `CvDataTests.ABrokenPickedTone_FallsBackToTheTemplatesAccent_NeverToJunk` | failed as required |
| 7 | `CvDocument`: loop over `CvSections.Default` | `CvOutputTests.ThePdf_FollowsTheSectionOrder` | failed as required |
| 8 | `CvDocument.Accent`: always the default | `CvOutputTests.ThePdf_UsesTheAccentOfTheData` | failed as required |
| 9 | `Cv.cshtml`: loop over `CvSections.Default` | `CvOutputTests.TheCvPage_ListsItsSectionsInTheTemplatesOrder_WithItsHeadings` (8 of 9; Software's order is the default, so it cannot fail) | failed as required |
| 10 | `Cv.cshtml`: print `c.Status` again | `CvOutputTests.TheCvPage_PrintsTheTemplatesCertificationStatusWords_NotTheEnumNames` (9 of 9) | failed as required |
| 11 | Healthcare `accent` set to `#8fd3c9` (low contrast) | `CvManifestTests.TheCvAccent_AndEveryPickableAccent_ReachBodyTextContrastOnWhite` and `EveryManifest_SetsItsCvOrderAndAccent` (healthcare) | both failed as required |
| 12 | `CvDocument.Body`: the `skills` case calls `ProjectsSection` | none of the 24 existing `CvOutputTests` cases | **not caught: a gap** |

Mutation 12 was the gap. It was closed with `CvOutputTests.ThePdf_DrawsEachSectionKeyAsItsOwnSection`, one case per key: the PDF of an order naming only that key over
full content equals the PDF of content holding only that section in the default order, and differs from the PDF with no sections. Re-run: green on `HEAD` plus the test
(28 `CvOutputTests` cases), and mutation 12 now fails it for `skills` and `projects`.

**Whole suite** on an LF export of `HEAD` plus the new test (built with `-p:TailwindRequired=true`, as CI builds it): **2534 tests, 2534 passed, 0 failed, 0 skipped.** The two
known baseline tests (`SoftwareParityTests.DemoPersona_RendersByteForByteLikeTheSnapshots`, `OnboardingAccessibilityAccentTests.WithNoAccentPicked_ThePublicPageHasNoAccentOverride`)
passed on the LF export, as expected for a host whose only problem is CRLF; they were not re-run on the CRLF worktree here. The rebuilt `app.css` is byte-identical to the committed
blob (this phase adds no Tailwind classes). `dotnet build tools/CvAtsReview` succeeds with 0 errors.

**Looked at in the running app** (the worktree build on `http://localhost:5187`, a throwaway LocalDB database since dropped, driven with a real browser): the owner was created at `/setup`, the wizard
published Finance & Accounting with its sample content, then `/admin/template` switched to Healthcare and to Software (the content stayed Finance's sample).
- Finance & Accounting `/cv`: headings Professional experience, Qualifications, Selected engagements, Skills & systems (the table's order, the template's wording); status words
  Qualified, Studying, Next up (no enum names); accent variable `--c-accent-strong` 21 55 92 (#15375c).
- Healthcare `/cv`: Licences & registrations, Clinical experience, Clinical skills, Research & initiatives; status words Current, In progress, Planned; accent 17 94 89 (#115e59).
- Picking Rose in the wizard's review step (Healthcare) and publishing changed the `/cv` accent variable to 159 18 57 (#9f1239) and kept the order. The accent is picked in the wizard's review step, not in `/admin/profile`
  (the plan's wording was wrong).
- Software `/cv`: Experience, Skills, Selected projects, Certifications; status words Earned, In progress, Planned; the Rose pick was kept across the template switch.
- A full-page screenshot of the Finance & Accounting `/cv` was viewed.

**Not looked at.** `/cv.pdf` was not seen on any template. In the running app on this host `/cv.pdf` returns HTTP 500: `QuestPDF 2026.9.1` no longer uses system fonts, and the document asks for "Arial", which is not
available here (`DocumentDrawingException`). The tests turn `ThrowOnMissingFontFamilies` off, so they do not meet this. `FontFamily("Arial")` is unchanged since before Phase 6a (present at `9488463`) and the app never sets
`ThrowOnMissingFontFamilies` or registers a font, so Phase 6a did not cause it. The PDF's order, heading case and accent colour are therefore proved by the byte-comparison tests only, never by eye, and
`/cv.pdf` may fail the same way on any host without Arial (the "PDF font gap" is wider than the missing `▸` glyph and needs its own look). The other six templates' `/cv` pages
were covered by tests, not by eye, and only Finance & Accounting's HTML was screenshotted.

#### Phase 6c: PDF fonts and per-archetype CV layouts (done, merged in #63)

Spec: `docs/superpowers/specs/2026-11-29-pdf-fonts-and-layouts-design.md`. Plan: `docs/superpowers/plans/2026-11-29-pdf-fonts-and-layouts.md`.
Branch `feature/phase-6c-pdf-fonts-layouts`. Recorded before the independent review.

**Run.** `dotnet build Portfolio.slnx -p:TailwindRequired=true`: 0 warnings, 0 errors. `dotnet test Portfolio.slnx --filter "FullyQualifiedName!~ImageProcessorTests" --no-build`:
2911 tests, 2909 passed, 2 failed, in 8 m 43 s (after the review fixes; the focused run of `PdfFontsTests`, `CvPdfStyleTests`, `CvOutputTests` and `CvPdfGlyphTests` was 72 tests, 72 passed; after Task 6 added five text-extraction tests, the same focused run was 77 tests, 77 passed). `ImageProcessorTests` was excluded on purpose (it crashes the test host on this Windows machine). The two failures are the known
CRLF-only ones on this checkout, not caused by this phase: `SoftwareParityTests.DemoPersona_RendersByteForByteLikeTheSnapshots` (the snapshot files are compared byte for byte and the
working tree has CRLF line endings) and `OnboardingAccessibilityAccentTests.WithNoAccentPicked_ThePublicPageHasNoAccentOverride` (its regex expects `\n` after the stylesheet link).
`CvPdfGlyphTests` (its own non-parallel xunit collection, because glyph checking is a process-wide setting that every host boot resets) renders all four presets, and every shipped
template's `/cv.pdf` with its sample content, with glyph checking on, and passes.

**Looked at.** The four preview PNGs (one per preset, the demo fixture, page 1, written by `CvPdfPreviewTests` when `CV_PDF_PREVIEW_DIR` is set; 110 dpi), each opened and viewed:
Showcase shows the "▸" marker as a real triangle in the bullets and the project metrics, accent title line and a thin accent rule under the header, accent headings with a grey rule;
Credentials has a solid accent bar above the name, contacts on separate lines, white-on-accent heading blocks with readable text and round bullets; Gallery has accent heading text with
no rule under the headings, an en-dash marker and one thin rule under the header; Results has a solid accent bar above the name, accent headings with a grey rule and round bullets.
Nothing overlapped or clipped at the page edges in any of them.

**Not looked at.** Only page 1 of a short demo CV was viewed, so a CV that runs onto a second page was not seen on any preset; no real owner's data, no right-to-left or
long-name content, and the `/cv.pdf` route in a running browser were not looked at (the PDFs were rendered by the test, not downloaded from the app). The text-extraction order check
(Task 6 of the plan) is included: the test-only package PdfPig 0.1.11 (Apache-2.0) was added to `tests/Portfolio.Web.Tests` with the owner's approval. `/og.png` was not changed to take the template's look.

**Known gaps.** Owner text in scripts the bundled fonts lack prints as replacement boxes or blanks in `/cv.pdf` and `/og.png`, and some text readers lose those characters too. This is the
deliberate price of `ThrowOnMissingTextGlyphs = false` (the alternative is HTTP 500 for the whole PDF). **Narrowed afterwards (see "Script fonts follow-up" below):** the owner is now told
(`/admin/cv`, "Characters" row), and everyday simplified Chinese, kana and CJK punctuation are drawn by a bundled Noto subset. Still boxes: Arabic, Hebrew, Indic scripts, Thai, emoji, Hangul,
traditional-only and rarer hanzi, and Japanese kanji outside GB2312 level 1.

**Deviations from the spec.**
- (a) QuestPDF auto-discovers fonts in the application folder, so there is no `FontManager` registration.
- (b) Glyph checking is off at runtime (see Known gaps) and covered by tests on the characters the code prints plus the shipped templates' sample text.
- (c) The spec asked the three non-Showcase presets to differ from Showcase and from each other in at least header, heading treatment and marker; with two header values that cannot hold,
  so the plan and `CvPdfStyleTests` require at least two differing parameters from Showcase and all four presets distinct.

#### Phase 6d: the share image per template (done, review findings fixed)

Spec: `docs/superpowers/specs/2026-11-30-og-image-per-template-design.md`. Plan: `docs/superpowers/plans/2026-11-30-og-image-per-template.md`.
Branch `feature/phase-6d-og-per-template`, rebased onto `develop` after Phase 6c was squash-merged (#63); only 6d's own commits moved.

**What changed.** `/og.png` follows the saved template. `OgStyle` (new) has one preset per layout archetype, chosen by archetype the way `CvPdfStyle` is: Showcase is the dark card
with today's layout; Credentials a light card with an accent bar across the top; Gallery a warm light card with a short accent rule under the name; Results a white card with a
full-height accent band on the left. Light cards draw the template's CV accent exactly when it reads; the dark card uses the owner's picked dark tone, otherwise the CV accent lightened
until its contrast with the card is at least 4.5:1 (`OgStyle.AccentFor`). `OgImage` draws from a style and an accent, and every text line is capped with an ellipsis (domain 1 line, name 2,
role 1, tagline 2) so owner text cannot push the card onto a second page. The endpoint uses the saved template only, never a preview. No migration, CSP change, package or script.

**Run.** `dotnet build Portfolio.slnx -p:TailwindRequired=true`: 0 warnings, 0 errors. `dotnet test Portfolio.slnx --filter "FullyQualifiedName!~ImageProcessorTests" --no-build`, run on
`bb7c3ce` (every commit but the last): 3008 tests, 3006 passed, 2 failed, 0 skipped, in 7 m 41 s. The two failures are the known CRLF-only ones on this checkout
(`SoftwareParityTests.DemoPersona_RendersByteForByteLikeTheSnapshots`, `OnboardingAccessibilityAccentTests.WithNoAccentPicked_ThePublicPageHasNoAccentOverride`), not caused by this phase.
`ImageProcessorTests` was excluded on purpose (it crashes the test host on this Windows machine), so the totals are not the whole suite. The last commit (`de05b2c`) changed test files only
(a line-break text case, a too-dark picked-tone case, one comment); after it the focused run of `OgStyleTests`, `OgImageTests`, `OgImageRouteTests`, `OgImagePreviewTests`, `PdfFontsTests` and
`CvOutputTests` was 97 tests, 97 passed, and the full run was not repeated. `OgImagePreviewTests` passes without doing anything unless `OG_PREVIEW_DIR` is set, so it is a tool, not a check.
Guards were shown to bite: with the four line caps removed, the long-text and line-break tests fail (3 pages); with a decoration's draw call removed, the decoration test fails for that preset;
with the endpoint changed to honour `?preview=`, the new first-request preview test fails while the older preview test still passes (it is masked by a warm cache, which is why the second test exists).
An Opus review of the whole branch (`bb7c3ce`) found no correctness, cache or security bug; its follow-ups are the last commit and the gaps below.

**Looked at.** All eight share-image PNGs, opened and viewed (written by `OgImagePreviewTests` when `OG_PREVIEW_DIR` is set; Casey Morgan fixture; one card and one long-text card per preset):
Showcase is the dark card with a lightened blue; Credentials has a teal bar across the top; Gallery has the short rust rule under the name; Results has a navy band down the full left edge.
On the long-text cards nothing overlapped or clipped: the name wraps to two lines and ends in an ellipsis (the cut can fall mid-word, for example "Low…"), the role is one line with an ellipsis,
the tagline is two lines about 95 px above the bottom edge, and the decorations hold their place.

**Not looked at.** The route in a running browser; a social platform's own link preview; a name that wraps to exactly two lines with no ellipsis; right-to-left or CJK text; an owner's real
data; each template's own accent on the cards (the previews use one accent per archetype; the contrast of every template and every offered accent is checked by a test, not by eye).

**Known gaps.**
- Scripts the bundled fonts lack print as boxes on the card (the Phase 6c gap). Narrowed afterwards: simplified Chinese and kana are drawn, and the CV check lists the fields that still
  print boxes (see "Script fonts follow-up" below). Arabic, Hebrew, Indic, Thai, emoji and Hangul are unchanged.
- A cold-start fallback image can be cached for up to an hour: if the first profile read fails or times out the card is drawn from configuration defaults, and when the profile later loads the
  provider's version does not move, so the cached entry stays valid. `/og.png` has never had the guard `/cv.pdf` uses (`SkipCacheIfFallback`); the card now also takes its look from those defaults.
  Existing behaviour, not caused by this phase; a follow-up should bump the version when a load replaces a fallback, or skip the cache while defaults are served.
- A hand edit of `TemplateKey` or `AccentColor` in the database is not evicted from the output cache until the entry expires (up to an hour), as for `/cv.pdf` and `/sitemap.xml`.
- ~~`IsHex` in `OgStyle`, `TemplateView` and `TemplateValidator` ended its pattern with `$`, which also matches before a trailing newline.~~ Fixed: the three now share `HexColour.IsValid` (`Services/HexColour.cs`),
  which checks the characters one by one (`#` and six ASCII hex digits, length exactly 7), so `"#aabbcc\n"` is refused everywhere. It was never reachable from owner input (the values come from shipped manifests).
  Tests: `HexColourTests` (the helper, plus each of the three call sites with a trailing newline).
- Social platforms cache link previews for days, so a template change may not show on an already-shared link until the platform refetches.

**Deviations from the spec.**
- (a) Credentials has no thin rule above the tagline. The spec described one; the plan dropped it and the code draws only the top bar.
- (b) The Showcase tagline is now drawn in the accent instead of the fixed light blue it had. Its layout, sizes and spacing are unchanged. Software with no accent picked therefore moves from the fixed
  `#60A5FA` to a lighter tint of its CV accent `#1D4ED8` (accepted in the spec).
- (c) The plan's own preview test was kept and a second one added (decided with the owner): the first cannot fail, because the cache ignores the query string.

#### Script fonts follow-up: a warning and a CJK fallback (branch `claude/script-font-warning`)

Closes the Phase 6c / 6d "Known gaps" line about scripts the bundled fonts lack, as far as the size budget allows. No migration, CSP change, package or script.

**What changed.**
- **Warning.** `/admin/cv` has a ninth row, "Characters" (`CvScriptCheck`), that lists the stored fields whose text has characters none of the bundled fonts can draw: the profile basics, the hero
  headline (it is the tagline on the share image) and, for each section that is on the CV, the fields the PDF prints, under the template's own section name (for example "Work: company"), each with
  the characters (the first six) and a link to the editor that changes it. It is advisory: it never changes the score or the points, a failing row counts as one to fix, and with nothing to report
  there is no row (a site with only drawable text keeps its eight rows). The check asks the fonts themselves (`PdfFonts.Undrawable`, through SkiaSharp), so it stays right if a font is added.
- **Fallback font.** `Assets/Fonts/NotoSansCJK-Subset.otf` (about 850 KB), the "Noto Sans CJK SC" face of Noto Sans CJK 2.004 reduced by `tools/fonts/make-cjk-subset.py` to the 3,755 level-1 hanzi of
  GB2312, kana, CJK punctuation and the full-width forms. Licence: SIL OFL 1.1, no Reserved Font Name (upstream `Sans/LICENSE`, shipped as `NotoSansCJK-OFL.txt` with the copyright line stored in the
  font). `PdfFonts.Stack` (Inter, Cv Symbols, Noto CJK) is the family list for the PDF and the share image. The share image is drawn by QuestPDF too, not by SkiaSharp text drawing (SkiaSharp is
  only used for upload processing and, now, the glyph check), so one list serves both.
- **Budget.** The fonts folder grew from 864 KB to 1.7 MB; `PdfFontsTests` caps the total at 2 MB and requires a licence file for every font file. The full CJK face is 16 MB per weight, so only a subset fits.

**Why this script.** A judgment, not a measurement (no data on who owns a site here): Chinese and Japanese are, I expect, the commonest non-Latin text owners would enter, and the subset fits the 2 MB budget.
Arabic (244 KB), Hebrew (27 KB), Thai (38 KB) and Devanagari (229 KB) full faces would each fit too and were not added; any of them is a small follow-up, but right-to-left needs its own look first (below).

**Limits, stated plainly.** Regular weight only (a bold name's Chinese characters are drawn in the regular face). The face is the Simplified Chinese one, so by construction a Japanese owner's kanji that are in GB2312 level 1 are drawn
in its Chinese forms (not looked at with Japanese text).
Not covered, so still boxes, and still flagged by the row: Hangul, traditional-only hanzi, rarer hanzi, Japanese kanji outside GB2312 level 1, Arabic, Hebrew, Indic scripts, Thai, emoji.
Right-to-left layout in the PDF was not tested: no font for an RTL script is bundled, so only boxes were seen.

**Found while checking.** The wording "ATS extraction loses those characters" was too strong. Text that prints as a box is dropped by PdfPig (the extractor the tests use) but recovered by Poppler's `pdftotext`
from the same file, so the row says "some PDF text readers (an ATS may be one) cannot extract them". Covered CJK text is extracted by both.

**Run.** .NET SDK 10.0.115 (Ubuntu package; `dot.net` was blocked by the session's proxy). `dotnet build Portfolio.slnx -c Release -p:TailwindRequired=true`: 0 warnings, 0 errors; `app.css` did not change.
`dotnet test Portfolio.slnx -c Release`: 3123 tests, 3123 passed, 0 skipped, in 8 m 31 s (the whole suite, `ImageProcessorTests` included, on Linux). New tests: `CvScriptCheckTests` (fires for Arabic, Hebrew, Thai,
emoji, Hangul and a rare hanzi; quiet for Latin, Greek, Cyrillic, drawable Chinese and kana, invisible characters, a section not on the CV, and every shipped template's sample content),
`MixedScriptRenderTests` (glyph checking on: what the rule calls drawable renders, what it calls undrawable makes QuestPDF fail; PdfPig extracts the covered text), more `PdfFontsTests`, one `CvCheckPageTests` case.
Guards shown to bite: with the CJK family removed from `PdfFonts.Stack`, 5 rendering tests fail; with `Undrawable` made to return nothing, 9 rule and page tests fail.

**Looked at.** Opened and viewed: a share-image PNG with Chinese, kana and Latin (all drawn, Latin in Inter); a share-image PNG with Arabic, Hebrew, Thai, Hangul and emoji (boxes marked "NO GLYPH", the Latin tagline fine);
page 1 of a mixed CV from QuestPDF's image path, and the same `.pdf` file rasterised by Poppler `pdftoppm` (same result: covered text drawn, the rest boxes, the "▸" marker intact); `pdffonts` on that PDF
(Noto subset embedded); the real `/admin/cv` HTML with the app's `admin.css` in headless Chromium (the "Characters" row, its wording, the fix link; score unchanged at 10 of 100).

**Not looked at.** The routes in a running app (the PDF and PNG came from the renderers and the page from the test host's HTML, on SQLite, not SQL Server); a bold Chinese name's weight; Japanese text; Traditional Chinese or
Korean (only confirmed as boxes by the tests); right-to-left layout; a multi-page CV with CJK; the page on a narrow screen; any social platform's preview.

### Phase 6: CV output per template
- Done in Phase 6a: `/cv` and `/cv.pdf` follow the template's section order, headings, status words and accent (see above).
- Done in Phase 6c: the PDF font gap is closed (Inter and a small symbol font ship under `Assets/Fonts`; QuestPDF reads no system fonts, so
  `/cv.pdf` and `/og.png` no longer fail on a host without Arial) and `/cv.pdf` has one preset per layout archetype (`CvPdfStyle`:
  header, type scale, heading treatment, impact marker, contacts). Spec: `docs/superpowers/specs/2026-11-29-pdf-fonts-and-layouts-design.md`.
  Software's PDF changed only by its font. `/og.png` taking the template's look was done in Phase 6d (see above).
- **Done in Phase 6b: the ATS score is computed on view, not stored.** It is an owner-only page (Admin > Tools > CV check, `/admin/cv`) that
  scores the CV the site shows right now. The original "stored on the profile" wording was dropped on purpose: content is written from five
  services plus import and template switching, and a template switch or a hidden section changes the score without any row changing, so a
  stored value would need a hook on every path. The offline tool is kept for maintainers and writes to `artifacts/` (git-ignored).
  Nothing else is open in Phase 6: `/og.png` taking the template's look was done in Phase 6d, and the script-font gap was narrowed in the follow-up above.

#### Phase 6b: owner-only CV check (done, merged in #62)

Spec: `docs/superpowers/specs/2026-11-29-cv-check-design.md`. Plan: `docs/superpowers/plans/2026-11-29-cv-check.md`. Branch `feature/phase-6b-cv-check`
(based on `origin/develop` at 3118c59). This is the second half of Phase 6: the ATS score now describes the signed-in owner's own CV and nobody else sees it.

**Scope.** A read-only page, Admin > Tools > CV check (`/admin/cv`), scores the CV the site shows right now, from the database, in the template's own section order
and wording. The public `/cv` no longer draws a badge or a rules panel. The committed `Seed/ats-report.json`, `CvAtsReportProvider` and its registration are gone.
`CvAtsReport` stays because the offline tool still builds it; the tool now writes `artifacts/ats-report.json` (git-ignored) and its score for the seed data is still 80.

**Decisions** (confirmed with the owner):
1. **Owner only.** The score and findings live in the admin area. The public `/cv` shows no score, no findings and no critiques, on any template.
2. **Rules only in the app.** The in-app check is the deterministic rule scorer: no network call, no API key, no third-party data flow. The Claude "impact and clarity"
   review stays in `tools/CvAtsReview` for maintainers.
3. **Computed on view, nothing stored, no migration.** The roadmap said "stored on the profile". Content is written from five services (`ContentEditor`, `ProfileEditor`,
   `OnboardingService`, `StarterContent`, `SiteProfileProvider`) plus import and template switching, and a template switch or a hidden section changes the score without any
   content row changing. A stored value would need a hook on every path; computing when the page opens (a few small queries) is always correct and has nothing to go stale.
4. **"Not applicable" and rescale.** A rule whose section is not on the CV (not in `CvData.SectionOrder`) earns and costs nothing, and the score is
   `round(earned / available * 100)`. A section that is on but empty still counts and still fails. A `CvData` with `SectionOrder == null` (the offline tool, the older scorer
   tests) treats every rule as applicable, so those results are unchanged. The page says "N of M points" next to the score.
5. **Menu item only.** One item "CV check" in the Tools group of the admin menu, after Backup and portability. No dashboard tile.

**Files.**
- Scorer and service: `Services/CvAtsRuleScorer.cs` (applicability, rescale, `PointsEarned` / `PointsAvailable`; `CvAtsFinding` gains a trailing `Applicable = true`), new
  `Services/CvCheckService.cs` (scoped; builds the rows and the fix links in the template's wording: a failing row links to the editors of the sections it reads, leaving out one that is switched off; a Not applicable row links to the
  Sections page; a passing row has no link).
- Page and menu: new `Pages/Admin/Cv.cshtml` and `Cv.cshtml.cs`, `Services/AdminMenu.cs` (one item), `Pages/Admin/_AdminIcon.cshtml` (one icon), `Program.cs` (one registration changed).
- Removed: the badge and panel in `Pages/Cv.cshtml`, `Services/CvAtsReportProvider.cs`, its test, `Seed/ats-report.json`.
- Tool and docs: `tools/CvAtsReview/Program.cs` and `README.md`, `docs/cv-ats-scoring.md`, `README.md`, `docs/new-user-guide.md`, and this file.
- Tests: `CvAtsRuleScorerTests` (an existing class that gained 11 tests), new `CvCheckServiceTests` and `CvCheckPageTests`; `AdminAccessTests` and `AdminMenuTests` adjusted for the new item; the Software `cv.html` snapshot (below).

**The one public output change.** The Software `/cv` snapshot (`tests/Portfolio.Web.Tests/Snapshots/software/cv.html`) loses the `<details>` block with `ATS Score: 80/100`
(18 lines; the block held 8 findings). Every other snapshot is untouched. The snapshot was edited by hand: running with `UPDATE_SNAPSHOTS=1` on the Windows checkout also
rewrote 13 unrelated files with hash and favicon noise, so that route was dropped. The edit is proved by `SoftwareParityTests.DemoPersona_RendersByteForByteLikeTheSnapshots`
passing on a true LF export (below), which compares every page snapshot byte for byte.

**Tests** (real output, from a separate verifier run on `HEAD` c524395). The build succeeded with 0 errors and 1 warning (xUnit2013 in `CvCheckPageTests`, fixed afterwards: the build is now at 0 warnings from this work). The CI stylesheet check was not part of these runs; see the last bullet of this list.
- **Working tree (CRLF, Windows):** `dotnet test Portfolio.slnx --nologo --filter "FullyQualifiedName!~ImageProcessorTests"`: **2908 run, 2906 passed, 2 failed, 0 skipped.** The two
  failures are the known CRLF ones (known gap 10).
- **LF export of `HEAD`** (the way CI builds it; recipe in known gap 11), same filter: **2908 run, 2908 passed, 0 failed, 0 skipped.**
- **These totals are not the whole suite.** They exclude the `ImageProcessorTests` class (21 passing cases plus the crashing theory), because the unfiltered
  `dotnet test Portfolio.slnx` cannot finish on the development machine (known gap 9).
- **Committed stylesheet.** `wwwroot/css/app.css` was regenerated from a true LF export, because removing the public badge from `Pages/Cv.cshtml` removed the last use of `max-w-md` (one rule, `.max-w-md{max-width:28rem}`, is gone). The CI stylesheet check (`git diff --exit-code -- src/Portfolio.Web/wwwroot/css/app.css` after a `TailwindRequired=true` build) was verified by rebuilding the stylesheet from an LF export of the final `HEAD` and comparing it with the committed file.
- Not run: a real SQL Server migration (this phase adds none). The tests use SQLite; the browser pass used SQL Server LocalDB.

**Mutation checks** (a true LF export of `HEAD` as the scratch copy; one change at a time; the named test run on its own; the file restored from `HEAD` and compared after each; the worktree was never mutated):

| # | Mutation | Test that failed | Result |
|---|---|---|---|
| 1 | `CvAtsRuleScorer`: the Skills rule's `applicable` argument `onSkills` becomes `true` | `CvAtsRuleScorerTests.SkillsSwitchedOff_IsNotApplicable_AndTheScoreIsRescaled` | caught |
| 2 | `CvAtsRuleScorer`: `100d * earned / available` becomes `100d * earned / 100` | `TheScore_IsEarnedOverAvailable_RoundedToAWholeNumber` | caught |
| 3 | `CvAtsRuleScorer`: Experience `applicable` `onExperience` becomes `onExperience && data.Experience.Count > 0` | `ExperienceOnButEmpty_FailsExperienceAndDates` | caught |
| 4 | `CvAtsRuleScorer`: `impactApplicable` `onExperience \|\| onProjects` becomes `onExperience && onProjects` | `ExperienceSwitchedOff_MakesExperienceAndDatesNotApplicable_ButImpactStillUsesProjects` | caught |
| 5 | `CvAtsRuleScorer`: `var projects = onProjects ? data.Projects : ...` becomes `var projects = data.Projects` | `ASectionNotOnTheCv_IsNotScored_EvenWhenItsRowsAreInTheData` | caught |
| 6 | `CvCheckService`: the `.Where(v => v.SectionEnabled)` filter (inside `FixesFor`, which `Build` calls) deleted | `CvCheckServiceTests.AFixLink_IsLeftOut_ForASectionTheTemplateHasSwitchedOff` | caught |
| 7 | `CvCheckService`: `status == Fail ? FixesFor(...) : []` becomes `FixesFor(...)` (fixes on every row) | `APassingOrNotApplicableRow_HasNoFixLinks` | caught |
| 8 | `AdminMenu`: the `Item("cv", "CV check", ...)` line deleted | `CvCheckPageTests.TheMenu_HasACvCheckItem_UnderTools_ThatIsCurrentOnThePage`, and `AdminMenuTests.ProfileAndContent_AreSubMenus_ThatReachEveryPageUnderThem` and `TheGroupsAndItems_AreThoseOfTheSpec_InOrder` (3 failed of 58) | caught |
| 9 | `Pages/Admin/Cv.cshtml.cs`: `[AllowAnonymous]` added to `CvCheckModel` | `CvCheckPageTests.AnonymousVisitors_AreSentToTheLoginPage` and `AdminAccessTests.EveryAdminPage_RequiresAuthorization_UnlessItIsExplicitlyAnonymous` | caught |
| 10 | `Pages/Cv.cshtml` (public): `<details><summary>ATS Score: 80/100</summary></details>` put back in the button row | `ThePublicCvPage_ShowsNoScoreAtAll_ForEveryTemplate` (all 10 template keys) | caught |
| 11 | `Program.cs`: the `CvAtsReportProvider` registration put back, with the class restored from `efbeb5b~1` | `NothingInTheApp_ReadsTheCommittedReport_OrNamesItsProvider` (it lists the two offending files) | caught |

All 11 were caught and none survived, so no test was added or tightened.

**Looked at in the running app.** An export of `HEAD` was built and served with Kestrel and driven with a real browser (headless Chromium). The app has no SQLite provider (the tests
use SQLite), so each site ran on its own throwaway SQL Server LocalDB database. Site A was the demo site (setup, then "Skip setup", which loads the demo persona); site B was a fresh wizard
site (Education template, "Add sample content for school teacher", Publish). Both used throwaway credentials.
- **Demo site:** CV check opened from the menu (Tools, current item marked); h1 "CV check", score 80, "80 of 100 points available. 1 check to fix."; Impact is Fix ("Only 29% of
  highlight/impact lines are quantified") with links "Edit experience" and "Edit work"; following "Edit experience" opened the experience editor.
- **Hide Skills** at Sections: score 78, "70 of 90 points available", the Skills row "Not applicable: the skills section is not on your CV." (70 / 90 rounds to 78; at that time the row had no link, and it now links to the Sections page, after the final whole-branch review). Skills was switched
  back on; the score was not re-read right after, but the later 1280 px and keyboard runs show the Skills row as Pass ("6 skill groups").
- **Education site:** the site's own Experience page lists 3 entries, and the CV check says "3 experience entries, all with Company/Title/Start"; score 65, 2 checks to fix (Contact: only an email was
  entered; Impact: 0% quantified) with links in the template's words ("Edit teaching experience", "Edit curriculum & initiatives"); none of the demo's numbers (4 entries, 29%, 192 characters,
  6 groups, 80) appear.
- **Anonymous `/cv`** on both sites: no "ATS", no score, no "quantif", no `<details>`; only "Download PDF" and "Print". **`/admin/cv` signed out** answers 302 to `/admin/login?returnUrl=%2Fadmin%2Fcv`
  on both sites (the trailing-slash form too).
- **Keyboard** (demo site, 1280 px, light): focus order Skip to content, the sidebar (CV check marked current), then the breadcrumb, "your CV page" (the link in the lede), "View your CV", "Download PDF", "Edit experience", "Edit work";
  the table has no tab stops except the fix links; Enter on the skip link set `#main-content` and the next Tab landed in main. Links show a 2.5 px blue outline; buttons and `summary` elements show the
  browser's default ring.
- **Widths** 390, 768 and 1280 px, light and dark, page overflow measured as `scrollWidth - clientWidth`: 0 at 390 and 1280 on both sites, and 0 at 768 on the demo site; **24 px at 768 on the
  Education site** (known gap 1). The console showed 0 errors across the session (2 font-preload warnings from the wizard preview).
- **Screenshots actually opened:** the demo CV check at 1280 px, with Skills hidden at 1280 px, and at 390 and 768 px (light and dark); the Education CV check at 768 px (light), 1280 px (light) and 390 px (dark);
  the Education Experience editor; both anonymous `/cv` pages (top part); four focus-state shots (skip link, edit link, Sign out, a summary). **Measured from the DOM only, not looked at:** the Education
  site's 390 px light, 768 px dark and 1280 px dark screenshots and the demo site's 1280 px dark one, the 620 to 1024 px width sweep, the focus order and focus-style values, the computed colours, the `/cv` text
  searches, the redirects, the console counts and the accessibility snapshot of the table at 390 px.
- **Not looked at:** `/cv.pdf` (known gap 8) and the Contact row passing on site B.

**Known gaps and owner decisions:**
1. **Fixed (admin CSS follow-up): table overflow at 641 to 840 px.** The shared `.adm-table` now folds into one block per row up to 52.5rem (840 px) instead of 40rem, in `wwwroot/css/admin.css`. Original report: The new page's table does not fit its card between about 641 and 840 px (on the Education site it sticks out by 15 px at 800 px and about 5 px at 820 px, and fits from 840 px). With long fix-link text, such as the Education template's, the page scrolls
   sideways: 24 px at 768 px and up to 131 px at 660 px (91 at 700, 11 at 780); on the demo site the table sticks out of the card by about 13 px at 768 px. Page scrolling (as opposed to the table sticking out of its card) happens between 660 and about 800 px; there is no page overflow at 640 px and below (the
   table is stacked) or from 800 px up. It is the shared `.adm-table` style, not new CSS from this phase: the Projects admin page also scrolls sideways at 700 px (86 px on the Education site). Fixing it needs
   CSS and was not done; the brief ruled out inline styles (CSP) and CSS written without telling the owner.
2. **Fixed: skip link.** `.adm a { color: var(--adm-accent) }` out-ranked `.adm-skip`; `.adm a.adm-skip` now sets `--adm-accent-text` (6.70:1 light, 7.56:1 dark measured) and a 3 px outline. Original report: the focused "Skip to content" link has the same text and background colour (rgb(29,78,216) in light, rgb(96,165,250) in dark), so its label is unreadable while focused. It is `.adm-skip` in the shared admin
   layout (`_AdminLayout.cshtml`), pre-existing, and not changed here.
3. **Fixed: column labels.** Cells carry `data-label` and a `::before` shows it while folded (CV check, content lists, import report); the markup is unchanged. Original report: at 390 px the stacked table shows no visible column labels ("Result", "What we found"); the rows read name, result, message, links. Screen-reader table semantics are intact.
4. The rule messages are generic, not in the template's words ("3 experience entries, all with Company/Title/Start", "highlight/impact lines" on the Education site); only the section names in the fix links use the
   template's wording. The rules are the same for every template.
5. `PortfolioContentService` returns empty lists when a query throws, so a database failure shows a low score instead of an error. Not changed.
6. "Quantified" is a digit-or-currency proxy; the `Mon YYYY` date format, the 220-character limit per line (highlight, project summary, impact line) and the 40 to 500 character profile summary rule are kept as they were.
7. There is no in-app Claude review; it stays in `tools/CvAtsReview`.
8. `/cv.pdf`, linked from the page, still needs the glyph fonts (the Phase 4a gap, wider than the missing `▸`, see Phase 6a). It was not opened in this pass.
9. **Test-run caveat.** The full `dotnet test Portfolio.slnx` cannot finish on the development machine: `ImageProcessorTests.Anything_ThatIsNotAnAllowedRasterImage_IsRejected` crashes the test host
   (four unfiltered attempts aborted after 1305, 2193, 1807 and 2183 tests). It is pre-existing: the verifier reported the same crash on a clean export of the merge base 3118c59, and this branch touches neither
   `ImageProcessor.cs` nor `tests/Portfolio.Web.Tests/Uploads`. The other cases of that class pass when run by themselves. The recorded totals exclude the `ImageProcessorTests` class
   (`--filter "FullyQualifiedName!~ImageProcessorTests"`) and are therefore not the whole suite. Whether CI hits the same crash is not known.
10. The two CRLF-working-tree failures on Windows: `SoftwareParityTests.DemoPersona_RendersByteForByteLikeTheSnapshots` and
    `OnboardingAccessibilityAccentTests.WithNoAccentPicked_ThePublicPageHasNoAccentOverride`. Both pass on an LF export.
11. **Note for future phases: an LF export on Windows.** Plain `git archive HEAD | tar -x` gives CRLF files on a Windows checkout (`* text=auto` and `core.autocrlf=true`), so the "LF export" still fails the same two
    tests (2906 passed, the same 2 failed). Use `git -c core.autocrlf=false -c core.eol=lf archive HEAD | tar -x -C <dir>`. The plan's Task 6 recipe was corrected.
12. No real SQL Server migration was run, because none was added; the browser pass did use SQL Server LocalDB.

#### Phase 7: cleanup, docs and the accessibility pass (done, review findings fixed)

Spec: `docs/superpowers/specs/2026-11-30-phase-7-cleanup-docs-design.md`. Plan: `docs/superpowers/plans/2026-11-30-phase-7-cleanup-docs.md`.
Branch `feature/phase-7-cleanup-docs`, based on `origin/develop` at af9779d (Phase 6d merged). Pull request #65; its CI build passed.

**What changed.**
- `docs/deploying-with-persistent-uploads.md` (new): the one place that says what a deploy must keep (the database, the uploads folder and the sign-in keys; the setup key is set for the first run and removed afterwards) and what it must not replace.
- `README.md`: the setup path is `/setup` and the admin, not editing config files; the seed files are not a read-time fallback; the uploads advice is said once and links the deploy guide.
- `docs/new-user-guide.md`: the owner's path comes first; file-based content management is an advanced section; the import takes an export file; the Skip-setup note about the Site section is marked advanced; the uploads advice moved to the deploy guide.
- `CONTRIBUTING.md`: the rule is "no content outside templates and the DB"; `Seed:Mode=Authoritative` is described as destructive (it discards edits made in the admin).
- `src/Portfolio.Web/appsettings.json`: comments only, no key or value changed. The `Site` comment (the demo persona and starting point), the two `Site` photo and analytics comments, `Uploads:Path` and `Seed:Mode` say what the code does.
- The three accessibility fixes (see Fixes) in `Styles/app.css`, `Styles/themes/design-ux.css`, `Pages/Projects.cshtml`, `Pages/About.cshtml` and the rebuilt `wwwroot/css/app.css`, with new tests in `PublicAccessibilityTests` and `ThemeStylesheetTests` and one regenerated Software snapshot.
- This file: the headings of Phases 6a to 6c now say "merged in #61", "#62" and "#63", and this record.

**Audit method.** Lighthouse 12.8.2 (13.x needs Node 22), axe-core 4.14.1, Chrome 158.0.8127.38, Node 20.19.1, with Playwright driving Chrome. The app ran in `Development` at `https://localhost:7239`, built in Release, on a throwaway SQL Server LocalDB database per template
(`PortfolioAudit_<key>`, dropped before each run). Each template was published through the real wizard (create the owner at `/setup`, pick the template, name "Casey Morgan", "Add sample content", Publish), then six pages were audited as a signed-out visitor:
`/`, `/projects`, the first case study, `/about`, `/experience`, `/contact`. Lighthouse ran its accessibility, SEO, best-practices and performance categories with its default settings on all six pages. axe-core ran the WCAG 2.0 and 2.1 A and AA rule sets plus the best-practice rules on the same six pages,
once in the light theme and once in the dark theme (set through the stored theme value). The keyboard check ran on the home page of each template: the first Tab stop is "Skip to content", every Tab stop has a visible focus indicator (outline or shadow), and the theme button toggles `aria-pressed` (the toggle was a scripted click, not Enter or Space).

**Results.** "Before" is the code before the fixes, "after" is `5d78e2a`; each number is the lowest of the six pages of that template. On every template, in both runs: Lighthouse accessibility 100, SEO 100, best practices 100, 0 Lighthouse accessibility failures, keyboard check ok.
The columns that moved are performance and the number of axe rules failing in light and dark mode. Performance is measured on localhost on a development machine and is indicative only.

| Template | Perf before / after | axe rules failing, light/dark, before | after | The rules found before |
|---|---|---|---|---|
| software | 99 / 99 | 3 / 2 | 0 / 0 | color-contrast (light), label-content-name-mismatch, empty-heading |
| data-analytics | 100 / 100 | 2 / 2 | 0 / 0 | label-content-name-mismatch, empty-heading |
| product-management | 100 / 100 | 2 / 2 | 0 / 0 | label-content-name-mismatch, empty-heading |
| healthcare | 97 / 100 | 1 / 1 | 0 / 0 | empty-heading |
| education | 100 / 100 | 2 / 2 | 0 / 0 | label-content-name-mismatch, empty-heading |
| design-ux | 100 / 100 | 2 / 1 | 0 / 0 | color-contrast (light), empty-heading |
| photography-film | 100 / 100 | 1 / 1 | 0 / 0 | empty-heading |
| marketing-content | 100 / 100 | 1 / 1 | 0 / 0 | empty-heading |
| sales-bd | 98 / 100 | 1 / 1 | 0 / 0 | empty-heading |
| finance-accounting | 100 / 100 | 1 / 1 | 0 / 0 | empty-heading |

Lighthouse accessibility was already 100 before the fixes, so its score hid all three problems; axe found them. By rule, before: color-contrast on 2 templates (all six pages, light mode only), label-content-name-mismatch on 4 (`/projects`), empty-heading on all 10 (`/about`).
After: no axe rule fails on any of the 60 pages in either theme. The raw before and after data are scratch files and are not committed.

**Fixes.** Each rule, the files, the test that fails without the fix, and the templates it touches:

| Rule | Files | Test | Templates |
|---|---|---|---|
| color-contrast | `Styles/app.css` (base light `--c-accent` 37 99 235 to 32 90 225), `Styles/themes/design-ux.css` (light `--c-accent` 190 63 10 to 180 58 9), `Pages/Projects.cshtml` (proof links `text-accent/80` to `text-accent hover:text-accent-strong`), `wwwroot/css/app.css` (rebuilt from an LF export), `Snapshots/software/projects.html` (the proof-link class) | `ThemeStylesheetTests.AccentText_OnTheAccentTint_MeetsBodyTextContrast`, `ThemeStylesheetTests.NoPublicPage_SetsTextInATranslucentAccent`; the re-audit shows no color-contrast | software and design-ux in light mode (the token is per template; the proof-link class is in the shared work page, which the showcase and credentials layouts use) |
| label-content-name-mismatch | `Pages/Projects.cshtml` (the cover button's `aria-label` ends with the "1 / N" counter it shows), `Snapshots/software/projects.html` (two aria-labels) | `PublicAccessibilityTests.EveryCoverButtonOnTheWorkPage_HasItsVisibleTextInItsAccessibleName` | audited on software, data-analytics, education, product-management; the same shared work page also serves healthcare |
| empty-heading | `Pages/About.cshtml` (with no headline the "About" label is the h1; with a headline it is unchanged) | `PublicAccessibilityTests.TheAboutPage_HasExactlyOneHeadingOfLevelOne_AndItIsNotEmpty` | all ten |

Each new test was run before its fix and failed (the theme stylesheet class 2 of 11, the cover-button test 4 of 4 cases, the About test 10 of 10 cases); a later test (`6f1b87e`) covers the About page when it does have a headline.
The fixes changed Software's public output on purpose, in two places only: the projects page snapshot (`tests/Portfolio.Web.Tests/Snapshots/software/projects.html`, 2 lines in each of `d69ca0a` and `3651e86`) and Software's light accent token (37 99 235 to 32 90 225).
The Software `about.html` snapshot is unchanged.

**Run.** Verified on `4843d18` (every commit but this record), on Windows with `core.autocrlf=true`.
- `dotnet build Portfolio.slnx -p:TailwindRequired=true`: 0 warnings, 0 errors.
- `dotnet test Portfolio.slnx --filter "FullyQualifiedName!~ImageProcessorTests" --no-build`: **3029 run, 3027 passed, 2 failed, 0 skipped** (8 m 49 s). The two failures are the known CRLF-only ones, `SoftwareParityTests.DemoPersona_RendersByteForByteLikeTheSnapshots` and
  `OnboardingAccessibilityAccentTests.WithNoAccentPicked_ThePublicPageHasNoAccentOverride`. `ImageProcessorTests` was excluded on purpose (it crashes the test host on this machine, Phase 6b known gap 9), so these totals are not the whole suite.
- LF export of `4843d18` (`git -c core.autocrlf=false -c core.eol=lf archive HEAD | tar -x`), built with `-p:TailwindRequired=true`: 0 warnings, 0 errors. On it, `SoftwareParityTests` and `OnboardingAccessibilityAccentTests` together: 21 run, 21 passed, 0 failed, so both known failures pass there.
  The full suite was not repeated on the export.
- The committed `wwwroot/css/app.css` equals the stylesheet the LF build produced (`cmp` reports no difference), which is what CI's `git diff --exit-code` on that file checks.
- Docs: the link check over `README.md`, `CONTRIBUTING.md`, `docs/new-user-guide.md`, `docs/deploying-with-persistent-uploads.md` and this file (links under `../../labels/` ignored) found no broken link; the Task 1 baseline before any edit was 30 links in 9 files, none broken.
  The check that `appsettings.json` differs from `develop` only in `//` comment keys passed.
- The ten scratch databases were dropped and no audit app process was left running.
- Not run: a real SQL Server migration (this phase adds none). The independent review came after this run (see Review below).

**Deviations from the plan.**
- (a) The deploy guide does not say the artifact is built "from a fresh checkout". The pipeline uses a self-hosted pool with no checkout or clean step, and the repo only shows that `App_Data/` is git-ignored and that the project file declares no content item for it.
- (b) The plan said the seed JSON files are a read-time fallback. They are not: only the `Site` section is the fallback when the database cannot be read, and the seed files only fill an empty database. README and CONTRIBUTING say so.
- (c) The plan's README text stated the uploads advice twice. It is now stated in full once, in the deploy guide; the README and the new-user guide only link to it (the README's Build & publish paragraph is a short pointer), as the spec's acceptance criterion asks.
- (d) In `appsettings.json` the Authoritative comment says the `Site` section overwrites the stored profile on its first read after each start (`SiteProfileProvider.LoadOrCreateAsync`), not "at every start".
- (e) The fixes changed Software's public output on purpose (see Fixes): the `projects.html` snapshot and its light accent token; `about.html` is unchanged.

**Design choices** (not defects).
- With no About headline, `/about` shows the existing "About" eyebrow label as its h1 (small, eyebrow-styled) instead of an empty h1.
- A template's owner-pickable accents that do not reach 4.5:1 on the accent tint are recorded as gaps, not changed (design-ux "coral", data-analytics "orange", marketing-content "cyan"): changing a shipped accent option is a design decision.

**Review.** An independent review of the whole branch by the Opus `quality-reviewer` agent (merge base af9779d, 17 commits at the time) returned "merge after fixes" with no Critical findings. Three Important findings: `docs/seo-analytics.md` still told owners to set the Google Analytics ID in `appsettings.json`; `.github/pull_request_template.md` still stated the old content rule; this record overstated the keyboard check. Three Minor findings: this record's "record below" pointer; the deviation (c) and setup-key wording; the deploy guide did not say the bundled pipeline replaces `appsettings.Production.json`. Two more wording fixes came with them: the deploy guide's static-file-handler sentence and the README "opens right after `/setup`" wording. All were fixed in `707a014` and in the commit that follows it. Minor items deliberately deferred: the deploy guide's "Migrations are applied when the app starts" holding only when a connection string is set; the Docker and IIS hosting examples, which cannot be verified here (hedged in the guide); the FtpUpload `clean` semantics resting on the task's documented behaviour; `CONTRIBUTING.md` line 39 being longer than its neighbours; the `appsettings.json` `//PhotoUrl` and `//Mode` wording; the design-ux "coral" accent option (`#be3f0a`) now differing from the new default (`#b43a09`), a one-line manifest change left for an owner decision; the translucent-accent test not covering variant prefixes; the latent video-cover label; and `.btn-primary:hover` contrast. The review did not run builds or tests, and after these docs-only fixes no code, CSS or template file changed, so the test results recorded above still hold.

**Not looked at.** Screen readers (NVDA, JAWS, VoiceOver); real devices and touch; the mobile menu and a form (the contact form) by keyboard; the keyboard check tabbed the home page only, and the theme button was toggled by a scripted click, not by Enter or Space; a social platform's or a search crawler's own view of the pages; right-to-left and CJK text; the pages behind the admin sign-in (the audit covers the public site only);
hover and focus states beyond the keyboard check (which covers the home page only); any accent an owner can pick (the audit published with no accent picked); an owner's real content (the audit used each template's sample content).

**Known gaps.**
- Nothing the audit reported is left open: all three rules are fixed. What follows is latent or out of scope.
- Fixed after Phase 7 (contrast follow-up): the owner-pickable light accents were checked against their own tint (`TemplateOnboardingManifestTests.EveryAccentOption_KeepsBodyTextContrast_OnItsOwnTint`, every option of every template, both modes, on `bg` and `surface`). Four were under 4.5:1 and were darkened: data-analytics "orange" `#c2410c` to `#b93b0a` (4.29 to 4.67), design-ux "coral" `#be3f0a` to `#b43a09` (4.41 to 4.80), product-management "green" `#047857` to `#047253` (4.49 to 4.86; not in the list above), and marketing-content "cyan" `#0e7490` to `#0d6f8a` (4.50 to 4.79; it was exactly on the line, not under it). An owner who had picked one of these sees a slightly darker accent. The default-token test (`ThemeStylesheetTests`) is unchanged.
- Fixed in the accessibility guard follow-up (was latent): the accent at 10% over `surface-2` was 4.16 to 4.55:1 in light mode on most templates. No accent was retuned: `.btn-primary`, the active `.filter-chip` and `.badge-earned` now set `text-accent-strong` (see the follow-up record below).
- Fixed with the contrast follow-up: the design-ux "coral" light accent now equals the design-ux default (`#b43a09`); the dark values already matched.
- Fixed in the accessibility guard follow-up (was latent): `.btn-primary:hover` was `bg-accent/20` with `text-accent`. That was 3.62 to 4.80:1 in light mode on every template (not only software and design-ux, as first written) and 4.15 to 4.20:1 over `surface-2` in dark mode on finance-accounting and marketing-content. Hover is now `bg-accent/15` with `text-accent-strong`.
- Latent: a video cover on a `/projects` card says "play" in its hover hint while its accessible name says "View ... media". No sample content has a video cover, so neither the audit nor the new test meets it.
- Fixed in the follow-up (was a test limitation): the translucent-accent check in `ThemeStylesheetTests` skipped variant prefixes. It now matches `hover:`, `focus:` and the like, and also scans the `@apply` rules in `Styles/`.
- Fixed in the follow-up (was a gap): `tools/a11y-audit` is a committed axe-core audit and `.github/workflows/a11y-audit.yml` runs it on demand and weekly (opt-in, not on pull requests). axe checks only the resting state, so hover and focus colours stay covered by the stylesheet contrast tests alone. It audits the sample content of each template on SQLite, not a wizard-published SQL Server site, so it does not cover content an owner adds.
- Performance numbers are localhost and indicative only. The totals above exclude `ImageProcessorTests`.

#### Accessibility guard follow-up (contrast gaps, tests, audit job)

Branch `claude/a11y-guard`, from `origin/develop`.

**Contrast fix.** No accent was changed. In `Styles/app.css`, `.btn-primary`, `.filter-chip.is-active` and `.badge-earned` set `text-accent-strong` instead of `text-accent`, and `.btn-primary:hover` uses `bg-accent/15` instead of `bg-accent/20`. Accent text on its own tint, lowest ratio over `bg`, `surface` and `surface-2` of all ten looks (Software included), computed from the theme tokens:

| Mode / state | Before | After |
|---|---|---|
| light, resting | 4.16 (sales-bd, surface-2) | 5.24 (software, surface-2) |
| light, hover | 3.62 (sales-bd, surface-2) | 4.86 (software, surface-2) |
| dark, resting | 4.98 (marketing-content, surface-2) | 6.90 (finance-accounting, surface-2) |
| dark, hover | 4.15 (finance-accounting, surface-2) | 6.31 (finance-accounting, surface-2) |

The look changes slightly: that text is the template's stronger accent (a little darker in light mode, lighter in dark), and the hover tint is a little weaker. Every owner-pickable accent passes too (`EveryAccentOption_KeepsBodyTextContrast_OnItsOwnTint`).

**Tests.** `ThemeStylesheetTests.AccentText_OnTheAccentTint_MeetsBodyTextContrast` and `TemplateOnboardingManifestTests.EveryAccentOption_KeepsBodyTextContrast_OnItsOwnTint` read the text token and tint opacities of the three components from `Styles/app.css` (`TintTreatments`), check `bg`, `surface` and `surface-2`, resting and hover. Against the old stylesheet both fail; against the new one they pass.

**Audit.** `tools/a11y-audit`: `A11yAudit.csproj` starts the real app on Kestrel with in-memory SQLite and a template's starter content (software: the demo seed); `audit.mjs` runs axe-core 4.14.1 (WCAG 2.0/2.1 A and AA plus best-practice) through Playwright over the public pages in both themes, and fails on a serious or critical violation, a page that does not load, an unstyled page, a wrong template or theme, or fewer than 10 pages for a template. Run: `cd tools/a11y-audit && npm ci && node audit.mjs`.

First run (Linux, Chromium via Playwright 1.63.0, 4 m 30 s): 220 pages audited (10 templates x 2 themes; 22 more were 404 because the template switches Talks or Blog off), 0 violations of any impact. To confirm it can fail, one run with the design-ux light accent set to a pale colour exited 1 with colour-contrast on 10 pages; that edit was reverted.

### Phase 7: Cleanup and docs (done, review findings fixed)
- Done in Phase 7: README, `new-user-guide.md` and `CONTRIBUTING.md` describe the owner's path (`/setup`, the wizard, the admin) and the rule "no content outside templates and the DB"; file-based content management is an advanced section; `appsettings.json` comments say what the code does; `docs/deploying-with-persistent-uploads.md` is the one place for deployment and uploads advice; an accessibility and Lighthouse pass ran on all ten templates (record above).
- Not done, by decision: removing `Seed:Mode=Authoritative` (kept, documented as destructive and advanced); a CI accessibility job on every pull request (an opt-in weekly job exists since the guard follow-up); the Phase 6d follow-up for the `/og.png` cold-start cache guard. The other Phase 6d follow-up, `IsHex` refusing a trailing newline, was done afterwards (`HexColour.IsValid`).
- Admin CSS follow-up (Phase 6b known gaps 1 to 3, fixed). Checked: `dotnet build Portfolio.slnx -c Release -p:TailwindRequired=true` (0 warnings, 0 errors; `app.css` unchanged, `admin.css` is not part of the Tailwind build) and the full `dotnet test Portfolio.slnx -c Release` (3075 passed, 0 failed) on a Linux container with SDK 10.0.115 from apt. In headless Chromium, on the real app (test host, SQLite, Education template, a copy served over a local port), page overflow (`scrollWidth - clientWidth`) was 0 at 390, 641, 700, 768, 800, 840 and 1024 px on `/admin/projects` and `/admin/cv`, in light and dark. With the old stylesheet the CV check page overflowed 107 px at 700, 39 at 768 and 7 at 800. The Projects overflow was not reproduced even with the old CSS, because the seed rows are short, so that part is proved only by the shared rule and the CV check result. The focused skip link measured 6.70:1 (white on rgb(29,78,216)) in light and 7.56:1 in dark, and the 2x screenshots were opened. The 390 px CV check screenshot (light) was opened and shows the labels. Not checked: the dark 390 px screenshot, the import report and content list tables in a browser (same CSS and `data-label` markup, covered only by the stylesheet tests), screen-reader behaviour of the folded table, a real SQL Server.

## 5. Risks

| Risk | Mitigation |
|---|---|
| Seeder deletes UI edits | Phase 0 first; tested explicitly |
| Open `/setup` on a public site | One-time `Setup:Key`, closes after owner exists |
| Upload abuse (huge files, polyglots, SVG scripts) | Allow-list raster types only, re-encode, size cap, no SVG uploads |
| Uploads lost on FTPS deploy | Configurable uploads path outside publish dir; documented |
| Ten templates drift apart | Four archetypes, shared partials, visual regression screenshots per template |
| Healthcare/legal content sensitivity | Preset copy warns against patient/client data |
| EF migration on populated DBs | Additive migrations only; no renames (D3) |

## 6. Template rules

See [template-authoring-guide.md](template-authoring-guide.md). Templates are data plus an
archetype, validated by automated tests, so a new profession needs no code changes.

## 7. Working agreement

- Implementation by Sonnet 5.5; each phase gets an independent review by Opus 5.5 before merge,
  and review findings are fixed before the next phase starts.
- No tool or assistant names in commit messages, code comments, or PR text.
- One branch and PR per phase (sub-phases where noted), small commits, `dotnet build` warning-clean
  and `dotnet test` green before review.

### Public accessibility edges (`claude/public-a11y-edges`)
Fixed the shared items above: mobile menu Escape, lightbox focus trap, skip-link focus, branded 404 for unknown addresses, About empty state. Intended snapshot change: all 14 `Snapshots/software/*.html` change only in the `<main>` tag (now `class="flex-1 focus:outline-none" tabindex="-1"`) and the normalised asset hash names. **Ran:** `dotnet build -p:TailwindRequired=true`; the full `dotnet test` on the final tree (3085 passed, 0 failed); Playwright Chromium, keyboard only, at 390 and 1280 px, on the Software demo pages (`/`, a project with two pictures) rendered by the test host and served statically (not by Kestrel on SQL Server), so the real response headers and CSP were not in play. **Looked at:** screenshots were taken but not opened; results are DOM assertions (active element, `aria-expanded`, dialog containment over 9 Tab and 9 Shift+Tab presses, focus returned to the opener). **Not done:** other templates in a browser, the 768 px width, screen readers, touch, the lightbox with a video, the caption clip at 1280 x 900.
