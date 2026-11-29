# New user guide

This guide is for anyone who wants to run the portfolio site locally, personalize it, and understand how the project is organized.

## 1. Prerequisites

The project is built with .NET 10 and SQL Server.

- .NET 10 SDK
- SQL Server LocalDB (recommended on Windows) or SQL Server Express
- A terminal and a code editor such as Visual Studio Code or Visual Studio

If you are using Windows, the default local configuration already points to LocalDB, so the quickest path is usually to install the SQL Server Express/LocalDB tooling and run the app as-is.

## 2. Run the app locally

From the repository root:

```bash
dotnet restore
dotnet run --project src/Portfolio.Web
```

The first run will:

- apply EF Core migrations
- seed the demo content into any empty table (existing rows are never changed) on the first start only; after that first
  pass has finished, a table you empty stays empty. The one exception is a new
  install that can still be claimed (a `Setup:Key` is set and the setup wizard is not finished): there the demo
  content waits for the wizard, so "start blank" really is blank (see "First run" below)
- launch over HTTPS by default at a local URL such as `https://localhost:7239`

Open the printed URL in your browser. The app also exposes health endpoints at:

- `/health` for liveness
- `/health/db` for database readiness

> If you do not have a database configured yet, the site can still start, but database-backed pages may show empty states until you provide a valid connection string.

## 3. Claim the site and use the admin

A fresh deployment has no owner. The first person with the **setup key** claims it; after that
`/setup` returns 404 for good. There is exactly one account: no sign-up, no second user, no roles
(the database itself refuses a second account row).

### First run

1. Choose a long random value (16+ characters) as the setup key and give it to the app **on the
   server only**, for example as an environment variable (`Setup__Key`) or in an
   `appsettings.Production.json` that is not committed. The `Setup:Key` entry in
   `appsettings.json` is intentionally empty: empty or shorter than 16 characters means `/setup` is
   disabled.
2. Start the app and open `/setup`. Enter the key, pick a user name and a password (12 to 128
   characters) and submit. Wrong keys are throttled: after 5 wrong guesses `/setup` refuses everything,
   even the right key, for 15 minutes. That count is kept in the app's memory, shared by all visitors, so
   restarting the app clears it; it is a brake on guessing, not a permanent lock.
3. You are sent to the sign-in page and, once signed in, straight into the **setup wizard** (see below).
   Afterwards, from `/admin` you can edit the profile (`/admin/profile`: name, title, summary, contact links), the
   home page introduction (`/admin/profile/hero`), the headline metrics (`/admin/profile/metrics`), the About page
   (`/admin/profile/about`) and the photo (`/admin/photo`). The three text editors use your template's own words for their
   headings and fields. Saving takes effect immediately, including the CV PDF, the share image and the sitemap.
4. Remove `Setup__Key` from the server when you are done; it has no further use.

### The setup wizard

The wizard at `/admin/welcome` takes about two minutes and needs no config file edits. Every step is saved as you
go, so a refresh, a sign-out or a new browser picks up where you left off. **Nothing is public until you press
Publish**: the draft is stored apart from the live profile, and the public pages, sitemap, CV PDF and share image keep
showing the placeholder site meanwhile.

1. **Template.** Choose a template by name in the box on the right, grouped by profession. The page shows a live
   preview with page tabs and a desktop or mobile width (all links; browsing saves nothing), the pages the template
   has, what a piece of work is called, whether sample content is available and any guidance (Healthcare reminds you never to publish patient data; Education reminds you never to publish pupil information; Design & UX and Photography & Film remind you to publish only work you have the right to show; Marketing & Content, Sales & Business Development and Finance & Accounting remind you to publish only figures and client names you may share; Finance & Accounting also warns against confidential financial data). The button reads "Use" and the template's name and "and continue" (or "Keep" when it is already chosen); only that button saves the choice to the draft.
2. **Basics.** Name, professional title, email, location (optional) and a short summary. Title and summary start
   from the template's suggestion; they are published as written, so edit them. You may leave a field blank or half typed while you move on; only publishing needs the name, title, email and summary complete and the email valid.
3. **Photo.** Optional. The photo goes through the same checks as the Photo page (JPEG, PNG or WebP, re-encoded,
   metadata removed) and is kept in a private area until you publish. There is no cropping step: the site shows
   the photo as a circle centred on the picture. Without a photo your initials are shown.
4. **Review and launch.** A live preview of your draft (owner-only, never indexed or cached, no analytics), the
   address your site will use, an accent colour from the template's list, and starting content: **blank**, or **sample
   content** (fictional entries so you can see a full site). A **Ready to publish?** checklist lists the template, your basics, the photo (optional) and the site address, each with a link to the step that fixes it, and **Publish my site** stays greyed out, with the reason beside it, until the list is complete. The preview has a **Search result** tab that shows how the page may appear in search results.

**Jumping between steps.** The four steps at the top of each page are buttons: click any of them, from any step, to go there. What you typed on the current step is saved first, even if it is unfinished, and each step says in words whether it is Done, To do, Needs attention or Optional. The only things checked on every save are that every field is within its length limit, that your name, title and location are plain text (no `<` or `>`), and that an accent or starting content is one the template offers; if a value breaks one of those, you stay on the step and see why. Everything else is checked when you publish, and the server checks it again whatever the button says.

Publishing applies everything in one transaction and refreshes the sitemap, CV and share image at once. Pressing it
twice, or replaying the request, changes nothing the second time.

On the first run, publishing replaces the placeholder profile that came from the `Site` section of
`appsettings.json` (hero text, metrics, About text, links, phone) with your answers: the metrics and the About page start
with your summary only, and you fill in the rest at `/admin/profile/metrics` and `/admin/profile/about`. A part you have
already edited there before you publish is kept as you wrote it: only the parts that are still the placeholder are replaced. (Advanced, for forks that ship their own `Site` section: if you edited the `Site` section before the first run and want to keep those values,
choose **Skip setup** instead. Skipping keeps the placeholder profile exactly as it is and loads the demo content into
any empty table, which is what a new install did before the wizard existed.)

**Sample content never overwrites or deletes anything.** It is added only to tables that have no rows at all; a table
that already has content is left exactly as it is, and the review step says which ones. For Software & IT the sample
is the built-in demo persona (the seed files); for Healthcare it is the template's fictional `starter.json`. Sample
rows come without the sample persona's profile text: your name, title and summary are always your own.

**Start blank only avoids adding rows.** It never removes any. An install that was first started with no `Setup:Key` and no
owner already seeded the demo persona at that start; if you add the key later and publish "Start blank", those demo rows
stay. Delete them yourself, or start the install with the key set from the beginning. Also: do not roll the
`AddOnboardingOutcome` migration back on a live site; running it Down then Up drops the recorded outcome, and the next
restart would refill a blank site with the demo content.

**Restarts.** Once the wizard has been published or skipped, the app never again seeds demo content at start-up, so a
blank site stays blank (only the choices above load demo content). Sites that existed before the wizard and installs with
no `Setup:Key` and no owner seed exactly as before on their first start-up pass, then record that the pass finished and are
pinned the same way (an emptied table stays empty). `Seed:Mode=Authoritative` is the explicit opt-in that keeps seeding as
configured at every start. One caveat for a site upgraded to this version: it cannot be told apart from one that has never
been seeded, so if you had already emptied a section on the old version, the first start after the upgrade fills it once
more; delete it again and it stays empty. A seed file you deleted on purpose is treated as an intentionally empty table and does not hold anything back. A seed file that is present but broken, or a missing seed folder, means the start does not count as finished (the site stays unpinned); fix it and the next start completes the job.

The site address on the review step is prefilled from the address the request arrived at. Behind a reverse proxy that
can be an internal host name: check it before publishing (or configure forwarded headers as described above).

Run the wizard again any time from the dashboard (**Setup wizard**). A re-run starts from what the site says now,
changes only the template, your basics, address, accent colour and photo, and never touches your hero, About text,
metrics or content rows. If you change your name on a re-run the short name (header wordmark) follows it, but the home
page headline built on the first run does not: edit it in `/admin/profile/hero`. An unchanged name leaves an edited short name alone. A site that existed before the wizard was added counts as already set up and is not sent
into it; an unfinished wizard only shows a prompt on the dashboard and never blocks any other admin page.

Sign-in locks for 15 minutes after 5 consecutive failures (any user name counts, because there is
only one account). Sessions last 30 minutes of inactivity and 12 hours at most; signing out also ends
the account's other sessions.

Because that lockout is shared, a stranger could fail on purpose to keep you out. Two things prevent
that. First, each client address may make only 10 sign-in attempts per 15 minutes, counted before the
account lockout or the password check, so one address cannot burn through the account's allowance.
Second, once you have signed in from a browser, it keeps a signed `lcv-device` cookie (one year,
`HttpOnly`, `Secure`, `SameSite=Strict`) and that browser is not stopped by the lockout: it still has
to supply the right password. A browser without the cookie, such as a new device, waits out the
15 minutes or uses `reset-owner`. Resetting the password invalidates the cookie everywhere, and so does
anything that changes the stored password hash, such as an automatic rehash when the hashing settings
are upgraded at a later sign-in. A browser holding the cookie also gets its own sign-in allowance,
separate from its address, so someone sharing the owner's address cannot use it up.

The per-address limit uses the address the server sees. Directly on IIS (in-process) that is the
visitor's real address. Behind any other reverse proxy or load balancer, every visitor appears to come
from the proxy unless forwarded headers are configured for it (see the note below), and the limit then
applies to all visitors together.

> The site must be served over HTTPS outside Development: the sign-in, anti-forgery and flash cookies
> are `Secure` and the app refuses to issue them on plain HTTP. Behind a TLS-terminating reverse
> proxy (anything other than IIS/ANCM), set `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true` so the app
> sees the original `https` scheme and client address. That setting trusts the forwarded headers from
> any sender, so only use it when the app can be reached through the proxy alone, and only behind a
> proxy that appends to or overwrites `X-Forwarded-For`. A proxy that passes the header through lets an
> attacker send a different value on every request and get a fresh per-address allowance each time.

### Managing your content

Once the wizard has run (or you skipped it), everything the site shows besides your profile is edited in the
browser under **Content** (`/admin/content`). There are seven editors, named in your template's words (Software & IT says
experience, skills, work, certifications, talks, testimonials and blog; Healthcare says clinical experience, clinical skills, research & initiatives,
licences & registrations, presentations, references and articles):

| Editor | Address | What an entry has |
|---|---|---|
| Experience | `/admin/content/experience` | employer, role, dates (or "current role"), summary, highlights, tools |
| Skills | `/admin/content/skills` | a name in a group (groups follow the template's order on the site and the CV) |
| Work (projects) | `/admin/content/projects` | title, web address name, summary, write-up, impact lines, links, a cover image and gallery images |
| Certifications | `/admin/content/certifications` | name, issuer, status, date, links to the credential, certificate and badge |
| Talks | `/admin/content/talks` | title, type, event, date, a YouTube video (a link or the video id) and a link. The public page lists talks newest first by date, so this list has no Move buttons |
| Testimonials | `/admin/content/testimonials` | the quote (plain text), the person, their role and organisation, and a source link. They appear in a block on the home page in the order shown |
| Blog | `/admin/content/blog` | title, web address name, description, date, tags, a cover image (with alt text), the text in Markdown, and a **draft** box. Posts are listed newest first by date, so there are no Move buttons; each row says Draft or Published |

Each editor lists its entries in the order the public page shows them (talks: newest first by date). You can **add**, **edit**, **remove** and
**reorder** them, and a blank site can be built from here alone:

- **Reordering** uses **Move up** and **Move down** buttons beside each entry, so it works with a keyboard and a screen
  reader. The order is saved as soon as you press one. If the list was changed somewhere else (another tab, or a
  save that happened at the same moment), the move is not applied and the list is shown again as it is now. If you add an entry at the very moment the order of the list changes elsewhere, the form stays filled in and asks you to press Save again. Loading sample content in the wizard, or seeding with `Seed:Mode=Authoritative`, does not interfere with this check and cannot leave two entries in one position. A new experience entry goes to the top of the list (so the newest role comes first on the
  site and the CV); the other sections add new entries at the end of the list (Skills: the end of their group). There is no drag and drop.
- **Removing** always goes through a confirmation page that says what goes with the entry: the page address of a project
  stops working (it answers "not found"), and the images you uploaded for it are deleted from storage. Removing an entry
  never touches any other entry or section.
- **Work addresses.** A project's web address name is built from its title (`ward-handover-redesign`), made unique with a
  number if needed, and does not change when you retitle the project. Change it yourself only if you must: links to the
  old address stop working. Reserved words (`new`, `edit`, `admin`, ...) and anything that is not lower-case letters,
  digits and single hyphens are refused.
- **Images.** The cover image is uploaded on the project form; gallery images are added one at a time on the project's
  **Images** page. Both need a description (alt text) for people who cannot see the image. They go through the same
  checks as the profile photo (JPEG, PNG or WebP, re-encoded, metadata removed, up to `Uploads:MaxBytes`, stored under
  random names in `Uploads:Path`). Replacing or removing an image deletes the old file, unless another entry still uses it;
  images that ship with the site (`/img/...`) are never deleted.
- **Dates** are typed as you would write them on a CV: `2021`, `Mar 2021` or `2021-03`. An end cannot be earlier than the
  start, and an entry marked earned/current cannot be dated in the future.
- **Links** must be full `http://` or `https://` addresses. Everything is plain text; anything that looks like markup
  (`<b>`, `<script>`) is refused. A few older entries that ship with the site point at files of the site itself
  (`/img/...`); they keep working and can be saved unchanged, but you cannot type a new site-relative link.
- **Template wording and fields.** Labels, hints and the name of one entry ("Initiative", "Licence or registration") come
  from the template. A template may leave out an optional field (Healthcare has no badge image link); a field that is left
  out of the form keeps whatever value is stored, so switching templates never loses data. Sensitive templates show their
  guidance on every editor (Healthcare: never publish patient-identifiable information).
- **Two tabs.** Every entry carries a version. If you open an entry in two tabs and save in both, the second save is refused
  with a message that says nothing was saved and your typing is still on the page; reload to see the latest version.
- **Unsaved changes.** The edit forms warn before you leave with unsaved changes. That uses one small script file served by
  the site; the admin pages run no inline script, and the form works without it.

Every save makes the public pages, `sitemap.xml`, the CV (HTML and PDF) and the share image follow at once; there is nothing
to restart or clear.

**Deleting everything.** Emptying a section really empties it. Once the wizard has been published or skipped, or (on a site
that never used the wizard) the first start-up seeding pass has finished, the app never seeds demo content at start-up again,
so a restart does not refill a table you emptied. Only `Seed:Mode=Authoritative` still seeds as configured, because you asked
for the seed files to be the source of truth.

**Backups.** Your content is in the database and your uploaded images are in `Uploads:Path`; back up both (see [Deploying with persistent uploads](deploying-with-persistent-uploads.md#backups-and-moving-a-site); a database
backup alone restores the entries but not the images they point at). For a portable copy of the content itself, use the one-file
export described under [Export and import](#export-and-import-backup-and-moving-between-sites) (it lists the image files it uses, but does not contain them).

### Your home page introduction, metrics and About page

Three more editors sit next to the profile page and are named in your template's words (Software & IT says "Home page hero",
"Headline metrics" and "About page"; Healthcare says "Home page introduction", "Key figures" and "About you"). They are linked from the
dashboard and from `/admin/profile`.

| Editor | Address | What you set |
|---|---|---|
| Home page introduction | `/admin/profile/hero` | the headline (required), a short line above it, a highlighted part of the headline and an introduction |
| Headline metrics | `/admin/profile/metrics` | up to 8 figures, each a value (required), a unit and a label. Move up / Move down / Remove / Add buttons change the rows on the page; nothing is saved until you press Save |
| About page | `/admin/profile/about` | the page headline (required), paragraphs (blank line between them, up to 10), up to 6 value cards (title and text), a "currently" note and up to 30 focus areas, one per line |

All of it is plain text: anything that looks like a tag (`<b>`, `<script>`) is refused, never run, and the public pages print what you
type as text. A template can leave a field off the form (Healthcare has no unit on its figures and no highlighted headline part): whatever is
already stored in a field you cannot see is kept, never erased by a save. If the same page is open in two tabs, or the setup wizard publishes
while you are editing, the second save is refused with a message that says nothing was saved, and your typing stays on the page so you can reload
and apply it again. The wizard's first publish replaces only the placeholder parts: a hero, metrics or About text you have already edited is kept.

### Choosing which sections your site shows

`/admin/sections` (named "Site sections" in Software & IT and "Pages of your site" in Healthcare) lists the sections your template has, in the order the menu shows them.
For each you can switch it on or off, give it your own name in the menu (leave the box empty for the template's name) and move it up or down; **Save** writes everything at once.

- **Hiding never deletes anything.** A hidden section disappears from the menu, the home page, the sitemap, the search-engine markup and the CV, and its page answers "not found",
  but every entry stays and comes back when you switch it on. Healthcare starts with Articles and Presentations off; you can switch them on here.
- **Only your template's sections.** You cannot add a section the template does not have, and a template can mark a section as always on (none of the shipped ones does).
  At least one section that has its own page must stay on, and two sections cannot share a name (compared without regard to case). Names are plain text, at most 40 characters.
- **The order** is the order of the menu (and of the pages in the sitemap). Blocks on the home page keep their fixed positions; they only follow whether their section is on.
- **What is stored.** Only what differs from your template, plus every choice you have already made: an unchanged page stores nothing on a fresh site, a name equal to the template's is dropped,
  and a section you switched on or off stays recorded as your choice (even when it later equals the template's default), so it is never forgotten by a later save. Sections you never touched
  follow whichever template is in use. A switch of template keeps your choices; the template page lists the sections a switch would show again. If the new template's defaults would leave no section in the menu
  (for example your site shows only a section the new template has off by default), the menu sections that are on now stay on and are saved as your choice, and the page says so; the same applies when the setup wizard changes the template.
  A switch is refused only when nothing is on even now. **Once you have made a choice for a section it cannot be reset to "follow the template"**: it stays as you set it (you can switch it either way). Saving this page under another template stores what differs from *that* template.
- **Limits to know.** Moving Contact or Testimonials has no effect on the menu (Contact is a fixed button, last in the mobile menu, and Testimonials is a block on the home page); those rows say so.
  Renaming a section changes its name in the menu and in the links back to it, not the headings, page titles or breadcrumbs of the page itself, which come from the template.
  A name may not match another section's name or short menu name, or the fixed "CV" entry, and may not contain invisible characters (a zero-width joiner or non-joiner between letters, as in Persian or Urdu names and emoji, is fine, and an emoji selector right after a symbol or digit; flag tag sequences, selectors anywhere else and names with nothing visible are refused). Names are compared without joiners, so a hidden joiner cannot make a duplicate.
- As on the other editors, a save from a page that was open before something else changed the profile is refused with a message that says nothing was saved.

### Export and import (backup and moving between sites)

`/admin/transfer` (named "Backup and portability" in Software & IT and "Save and restore your portfolio" in Healthcare; linked from the dashboard and the content hub) downloads
everything you have written as **one JSON file** and loads such a file again. It replaces hand-editing the seed files.

**Export.** The button downloads `site-export-<date>.json`: your profile (name, contact details, home page introduction, headline metrics, About text, template, accent colour and
the choices you made on the sections page, including choices for sections your current template does not list), every experience entry, skill, work entry (with its links, gallery images and proofs),
credential, talk, testimonial and blog post (**drafts included**, with the cover's description), and a list of the uploaded image files they use. It never contains passwords, stamps or database ids, and the file is indented and
in a fixed order, so two exports of the same data are the same file. **Image files are not in it**: the list says which `/uploads/...` files the data points at and whether each is on this site now. Back up
`Uploads:Path` too, and put the files back before importing if you want the pictures. Exporting changes nothing, so it is a plain download link.

**Import** is always two steps, so you see everything before anything is written:

1. Choose the file (a `.json` file of up to 2 MB). Tick **Also apply the profile** if you want the profile in the file to replace yours as well; left unticked, only the entries are imported. Press **Preview**.
2. The preview lists, table by table and row by row, what would happen: **Will be added**, **Will be updated**, **Already up to date** or **Not imported**, with the reasons and any notes (an image that was left out, an entry
   for a section your template does not have). **Nothing has been written yet.** Press **Apply** to write it, or **Discard**. A preview can be applied once, only from the session that made it, and for 10 minutes; after that, preview again.

What the import does, and does not do:

- **It never deletes.** It only adds and updates. An entry you have that the file does not name stays exactly as it is.
- **Matching.** A row in the file is the same entry as one you have when its key matches, without regard to case: a skill by its name, a credential by its name, a role by organisation + title, a work entry by its address name (built from the
  title when the file gives none, so loading the same file twice never adds a second copy), a post by its address name, a talk by its title, a testimonial by its author + the first 40 characters of its quote. A match is **updated**
  (fields the file does not mention are kept; a field the file sets to `null` is cleared) and anything else is **added**. If the file names the same entry twice, the first is used and the later ones are not imported.
- **Each row stands alone.** A row that does not pass the same checks as its editor (required fields, lengths, plain text only, web addresses only, dates, a post's Markdown limits) is **not imported** and the reasons are listed; the other rows go on. When you press Apply, every row that is valid is applied.
- **Order.** The order of the rows in the file sets the order on your site (within a skill's group); entries the file does not name follow after them. Talks and posts are ordered by date, so the file's order means nothing for them.
- **Images.** In an image field (photo, work cover, gallery picture, post cover) only an uploaded file (`/uploads/...`) that is already on this site, or a picture that ships with the site (`/img/...`, `/proofs/...`), is kept. A web address or an upload that is not here is
  left out and the preview says so; it **never removes an image you already have** (the stored image and its description stay; a gallery stays as it is if the file's list names a picture that cannot be kept). Only a field the file sets to `null` is cleared. Links and a credential's badge address may still be web addresses. Image files themselves are never written by an import.
- **The profile** (only if ticked) is applied as one piece, through the same checks as the profile pages, and only if it has not changed since the preview; otherwise none of it is applied and nothing is overwritten. The file's template is applied
  if you have it installed (an unknown template refuses the whole profile; it is never guessed), so importing a profile can switch your template, and the preview says so. Section choices are applied for the sections your template lists; settings for sections it does not list
  are shown as "not applied" and never switch anything on. An accent colour your template does not offer is left as it is. The import is refused for the profile if it would leave no section in the menu.
- **Changed since the preview.** If you (or another tab) change an entry between the preview and Apply, that entry is not updated and the page says so; nothing is overwritten.
- **Limits.** 2 MB, nesting at most 32 levels, and at most 100 roles, 500 skills, 200 work entries, 200 credentials, 300 talks, 200 testimonials and 300 posts per file; a file over a limit is refused whole. A file that is not UTF-8 JSON, has a property written
  twice in one object, has a missing, wrong or newer `schemaVersion` (this version reads 1), or is cut off is refused whole with a message. Properties this version does not read are ignored and counted in the preview.
- **Seed:Mode=Authoritative.** If your site is set to rebuild its content from the seed files at every start, the page says so: an import would be replaced at the next start. Change that setting first if you want to keep imported content.

**Writing a file by hand.** A minimal file is `{ "schemaVersion": 1, "content": { "skills": [ { "name": "Go", "group": "Backend" } ] } }`. Use an export as the reference for every field name. Dates are text (`2021`, `Mar 2021`, `2021-03`; a post's date
is `yyyy-MM-dd`), a certification's `status` is `Earned`, `InProgress` or `Planned`, a talk's `type` is `Video` or `Talk`, and a post that does not say `draft` is a draft.

**Moving to another template or site.** Import the file there. Without the tick, the entries come across and the other site keeps its own profile and template; a template hides what it does not use and never deletes it, so entries for a section the new template
lacks are kept and show if you switch to a template that has it.

### Forgot the password

There is no email reset. Whoever can run commands on the server resets it from the app folder:

```bash
dotnet run --project src/Portfolio.Web -- reset-owner        # development checkout
dotnet Portfolio.Web.dll reset-owner                         # published app (Portfolio.Web.exe on Windows)
```

It prompts twice for the new password without echoing it, then clears any lockout, signs out all
existing sessions and trusted browsers, and prints the account's user name, which covers a forgotten
name too. For scripts, pipe the password with `--password-stdin` or set
`OWNER_NEW_PASSWORD` for that one command (and unset it afterwards). The command talks to the
database, prints a result and exits; it never starts the web server.

The command reads the connection string from the same configuration as the site, in the shell you run
it from. On IIS the site's `ConnectionStrings__Default` usually lives in the site's environment or
application settings, which a command prompt does not have: set `ConnectionStrings__Default` in that
shell first (for example `$env:ConnectionStrings__Default = '...'` in PowerShell), or the command fails
with a message that the database is not configured.

### Uploaded photos and where they live

Photos are uploaded at `/admin/photo`, and project cover and gallery images in the Work editor: JPEG, PNG or WebP up to 5 MB (`Uploads:MaxBytes`). Each file
is decoded and re-encoded (so location and camera details are removed, rotation is applied, and
anything hidden inside the file is discarded), scaled to at most 1600 px on the long edge, saved under
a random name and served from `/uploads/<name>`. SVG, GIF and anything that is not a real raster
image is rejected.

Files are stored in `Uploads:Path` (by default `App_Data/uploads` under the app folder). That folder has to survive every
deployment, and a deploy that replaces the whole site folder deletes it. Read
[Deploying with persistent uploads](deploying-with-persistent-uploads.md) before your first deploy: it covers where the folder
is, how to move it, the bundled pipeline, and how to check that your photos survive.

Sign-in cookies and anti-forgery tokens are encrypted with ASP.NET Core Data Protection keys. If the
host does not keep those keys across restarts you will simply be asked to sign in again; configure a
persistent key location if that matters to you. The trusted-browser cookie depends on the same keys: if
they are lost on every restart or recycle (IIS without a loaded user profile, containers without a
mounted volume), trusted browsers stop working and the lockout protection above silently goes away
(it fails closed, so nobody gets in who should not, but the owner can be locked out again).

On IIS, enable "Load User Profile" for the application pool so the default key folder is kept. Elsewhere
the app has no setting for this, so add one line to `src/Portfolio.Web/Program.cs`, pointing at a folder
that survives restarts (a mounted volume in a container):

```csharp
builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo("/var/lib/living-cv/keys"));
```

Keep that folder private: anyone who can read the keys can forge the cookies.

## 4. Personalize the site


The app is designed so you can make it your own without editing code.

### Identity and copy

Your name, role, summary, contact links, home page introduction, metrics, About page and photo are entered in the browser: in the setup wizard first, then at `/admin/profile` (and its hero, metrics and About pages) and `/admin/photo`. See "Claim the site and use the admin" above.

The `Site` section of [src/Portfolio.Web/appsettings.json](../src/Portfolio.Web/appsettings.json) holds the demo persona's identity. It is the starting point for an empty database, and the identity the site shows if the database cannot be read. Editing it once your profile exists changes nothing, unless `Seed:Mode=Authoritative` is set (see "Advanced: managing content as files" below).

### Template

The wizard's first step picks the template; to change it later without running the wizard, go to `/admin/template`, where you pick the template that suits your profession: **Software & IT**, **Data & Analytics**, **Product & Project Management**, **Healthcare**, **Education**, **Design & UX**, **Photography & Film**, **Marketing & Content**, **Sales & Business Development** or **Finance & Accounting**.
Choose a template by name in the box on the right, and the public site is shown inside the page in that template's
layout, wording and colours, with tabs for each page and a desktop or mobile width (all links, so nothing is saved by
browsing). The button reads "Switch to" and the template's name; the template in use is marked "In use" and has no button. Switching never
deletes content: sections the new template does not use (for example Blog posts under Healthcare) are hidden from the
navigation, sitemap and CV, their pages answer 404, and everything returns if you switch back. The page shows what
stays hidden but kept. Healthcare shows a reminder never to publish patient-identifiable information.

**Education (the same layout as Healthcare).** A school teacher's site. The home page opens with your teaching qualifications and registration, then your teaching
experience, then your skills and your curriculum initiatives (what the template calls a piece of work), your references and a contact block. The menu follows the same order. Articles and
workshops are off until you switch them on (Sections page). Your held qualifications are also listed in the site's structured data for search engines; ones you are still studying for or have planned are not.
The look is a calm dark green (or warm cream) with a green accent you can change to terracotta, blue or gold. The template shows a note before you publish and repeats it on every editor:
never publish pupil-identifiable information (names, photographs, work samples that carry a name, behaviour, attendance, special educational needs or safeguarding details), and check your school's and
employer's policies first. The sample content is fictional: a made-up teacher, schools marked "(fictional)", three initiatives marked "(sample)" and qualifications from invented "Example ..." bodies,
with simple generated pictures that you replace in the project editor.

**Design & UX and Photography & Film (the gallery layout).** These two templates lead with pictures. The home page has a short introduction and a grid of
your featured work: each card is a large cover picture with the title, a one-line summary and a few tags underneath, and the whole card opens that piece. The
work page shows every piece in the same grid, with filter chips when you have used more than one category. Each piece opens as a case-study page: a wide cover,
your outcomes, the brief and process, the tools and links, then your pictures, which open in a viewer you can page through. A piece with no cover picture gets a
plain tile with its initials, so nothing looks broken while you are still adding images. Design & UX calls a piece a "Case study" and uses a quiet neutral
look with a warm accent; Photography & Film calls it a "Series" and uses a darker gallery look, square corners and a denser grid of wider cards. Both can start
with fictional sample content (clearly marked "sample") so you can see the layout before you add your own work. The pictures that come with the samples
are simple generated placeholders; replace them in the project editor.

**Marketing & Content, Sales & Business Development and Finance & Accounting (the results layout).** These three templates lead with numbers. The top of the home page is your introduction followed by a large band of
your **Key figures** (the Key figures page under Profile: each figure's value, unit and description, shown as big tiles; the band is hidden when you have none). Below it is a strip of **client names**
(the "Client" field of your work entries, each name once, in the order your work appears; they are plain text, not logos), then your featured work as cards, your skills and any testimonials. Each card has a cover
picture, the title, the client, and the **first line of the entry's Results** (the "impact" field): if that line starts with a short figure such as `+38%`, `2.1M`, `$1,200` or `10x`, the figure is
shown large and the rest of the line beside it; a line that starts with a word is shown as written. The entry's own page lists every result line the same way above the cover, then the situation and how it was won, the tools and links and your pictures.
So write each result with its figure first, one per line. Marketing & Content calls a piece a "Case study" and uses an ink-blue look with a magenta accent; Sales & Business Development calls it a "Deal" and uses a navy look with an emerald accent and
wider cards. Finance & Accounting calls a piece an "Engagement" and is **CV-first**: the menu opens with Experience and Qualifications, then Engagements, Skills, About and Notes, the hero button reads "View my full CV", the cards have shallow covers so the figures and words lead, the strip of names is headed "Entities and clients supported" (the "Entity or client" field), and the look is a restrained graphite (or paper white) with a steel-blue accent and a serif display face. Your held qualifications are also listed in the site's structured data for search engines (ones you are still studying for are not). Talks are off in all three and their YouTube field is hidden (video is a link, never a player, as in the gallery layout). All three show a note before you publish: only share figures and client names you are allowed to and ask before naming a client; Marketing & Content and Sales & Business Development also advise rounding or indexing confidential numbers, and Finance & Accounting says never to publish confidential financial data (unreleased results, client accounts, payroll or tax records). All can start with fictional sample content (clearly marked "sample"; the client names are invented). The pictures that come with the samples are simple generated charts and layouts; replace them in the project editor.

**Video is a link, not a player.** The gallery and results layouts never embeds video and never loads another site's player or script. To show a film, add a link in the
piece's links ("Watch the film") and use a still from the film as the cover picture: visitors see the still and follow the link. There is no separate poster setting; the cover picture is the still. If you
use a video file itself as the cover or as a gallery picture, the layout does not play it: the card shows a plain tile with a "Watch" link to the file, and the case-study page lists the file as a link (the picture's caption, then "Watch ..." as the link text). The project editor only uploads pictures, so such a link comes from an imported file or older content; for a film you add yourself, use the links field.
The template's YouTube field is hidden. Nothing you entered is removed either way.

Previews only work while you are signed in as the owner; visitors and search engines never see them. The preview
address is `/?preview=<template key>` and is marked noindex.

![Template switcher](images/template-switcher.png)

### Content and pages

Add, edit and reorder experience, skills, work, certifications, talks, testimonials and blog posts in the browser at `/admin/content` (see "Managing your
content" above).

**Blog posts and drafts.** A new post starts as a draft and is dated today. A draft is saved but appears nowhere on your site: not in the list, not at its
address (which answers "not found"), not in the sitemap, and nowhere else. Untick **Keep as a draft** to publish; tick it again to take the post
down at once (it is kept). **Preview** shows the text exactly as it will be published and saves nothing (on a new post too). Unlike Talks, the blog does not refuse a second post with the same title: the address name gets a number suffix (`my-post-2`) instead, so give each post its own title if you want them told apart. The text is Markdown: headings, bold,
italics, lists, quotes, tables, code and links work. **Raw HTML is shown as text, never run**, links must start with http, https or mailto (or be addresses
on your own site), and pictures must be http, https or on your own site; anything else is shown as plain text. Every link in a post gets `rel="noopener nofollow ugc"` (links to your own pages too); an email address that is turned into a link automatically does not.
A cover image is re-encoded on upload and needs alt text. The pictures a post uses stay in storage as long as any post still points at them.
If you keep your own `blog.json` seed file and load it with `Seed:Mode=Authoritative`, the same rules apply when it is shown: raw HTML in it is now escaped as text and its links gain the `rel` above (the shipped posts contain neither, so they look exactly as before); Authoritative seeding also removes posts you wrote in the browser that are not in the file, and the pictures uploaded for them stay in storage unused.
If your template does not show the blog (Healthcare keeps it off), the editor stays available with a note and nothing is published.

### Advanced: managing content as files

This section is for people who fork the project and keep their content in the repository. It is not for owners who edit in the browser.

The demo content lives in [src/Portfolio.Data/Seed](../src/Portfolio.Data/Seed), one JSON file each for projects, experience entries, skills, certifications, blog posts, talks and testimonials. Each table is seeded only when it is empty, so editing a seed file does not change a database that already has rows. A fork can also ship its own picture under [src/Portfolio.Web/wwwroot/img](../src/Portfolio.Web/wwwroot/img) and set `Site:PhotoUrl` to it; that, like the rest of the `Site` section, is only a first-run default.

To apply edited seed files and the `Site` section to an existing database, set `Seed:Mode` to `Authoritative` (for example `Seed__Mode=Authoritative` as an environment variable). Then at every start:

- table rows are added, updated and removed to match the seed files, and
- the stored profile is overwritten from the `Site` section on its first read.

**This discards what you did in the admin:** edits to the profile and its hero, metrics and About pages, the section settings (shown, hidden, renamed and reordered sections), and any entry you added or changed in the browser that is not in the files. It also replaces the photo URL, leaving an uploaded photo file in the uploads folder with nothing pointing at it. Do not turn it on for a site you edit in the browser. To load a one-off export file instead (the kind `/admin/transfer` downloads), use the import at `/admin/transfer`, which only adds and updates and never deletes.

### Images

For work pictures, use the project editor (`/admin/content/projects`): a cover picture on the project form and further pictures one at a time on its Images page. Every picture you upload needs a description, which becomes its alt text for people who cannot see it. Pictures are re-encoded on upload, so very large originals are reduced to 1600 pixels on the long side.

Upload your own photo at `/admin/photo` (see above). With no photo the home page shows a monogram of your initials.

### SEO and analytics

Every page ships schema.org JSON-LD (breadcrumbs, plus `Person`/`WebSite`/`CreativeWork`/`BlogPosting` where relevant) with no configuration needed. GA4 analytics is opt-in: enter your Measurement ID in the Google Analytics ID field at `/admin/profile` to enable it, or leave it blank to omit the analytics script entirely. See [docs/seo-analytics.md](seo-analytics.md) for the full picture, including why the `dev.` subdomain never reaches production analytics.

## 5. Recommended development workflow

A typical contributor loop looks like this:

```bash
dotnet build
dotnet run --project src/Portfolio.Web
```

If you change the data model, create a migration:

```bash
dotnet ef migrations add <Name> --project src/Portfolio.Data --startup-project src/Portfolio.Web
```

To see how your CV scores on the ATS-readiness checks, sign in and open **Tools > CV check**
(`/admin/cv`). The score is worked out from your own content every time you open the page, so
there is nothing to regenerate or commit. See [docs/cv-ats-scoring.md](cv-ats-scoring.md) for how
the score is calculated.

## 6. Common issues

### LocalDB is not available

If the app cannot connect to the database, install SQL Server Express or LocalDB and try again. You can also update the connection string in [src/Portfolio.Web/appsettings.Development.json](../src/Portfolio.Web/appsettings.Development.json).

### HTTPS certificate warning

The app is configured to launch over HTTPS by default. If you see certificate issues when launching locally, run:

```bash
dotnet dev-certs https --trust
```

### The app starts but content is empty

That usually means the database was not initialized successfully. Check the `/health/db` endpoint and review the startup logs in the terminal.

## 7. Project layout

A quick map of the repository:

- [src/Portfolio.Web](../src/Portfolio.Web) — Razor Pages app, configuration, and static assets (`Pages/Admin` owner area, `Security` sign-in, `Uploads` image handling)
- [src/Portfolio.Data](../src/Portfolio.Data) — EF Core context, entities, and seed content
- [tests](../tests) — the xUnit test suite
- [tools/CvAtsReview](../tools/CvAtsReview) — maintainers' offline ATS review tool
- [pipelines](../pipelines) — the Azure Pipelines definition (FTPS deploy; see [Deploying with persistent uploads](deploying-with-persistent-uploads.md))
- [docs](../docs) — implementation notes and design documentation

For contribution guidance, see [CONTRIBUTING.md](../CONTRIBUTING.md).
