# Deploying with persistent uploads

This guide is about what a deployment must keep and what it must never replace. It does not teach a hosting platform: where this repository cannot show how a host behaves, the guide says so and tells you what to check.

## What lives where

| What | Where | Survives a deploy? |
|---|---|---|
| Your content: profile, entries, the owner account | The SQL Server database named by `ConnectionStrings__Default` | Yes. A deploy replaces files, not the database. Migrations are applied when the app starts. |
| Uploaded pictures: profile photo, project covers and galleries, blog covers | The uploads folder, set by `Uploads:Path` | **Only if the folder is outside what your deploy replaces.** This is the one thing a deploy can destroy. |
| The setup key | `Setup__Key`, on the server only | Not needed after the first run. Remove it once the owner account exists. |
| Sign-in keys | The ASP.NET Core Data Protection key folder | Should be. See "Sign-in keys". |

The database holds only the address of each picture (`/uploads/<name>`), never the picture itself. A restored database whose pictures are missing shows broken images; a restored folder without its database shows nothing.

## The uploads folder

Pictures are saved under random names and served by the app at `/uploads/<name>`. They are stored outside `wwwroot` and served only at `/uploads/<name>`, and only as JPEG, PNG or WebP.

`Uploads:Path` (environment variable `Uploads__Path`) decides where they go:

| Setting | Meaning |
|---|---|
| empty (default) | `App_Data/uploads` under the app's content root, which is the folder the app is deployed to |
| relative path | resolved against the content root |
| absolute path | used as is, for example `D:\data\portfolio-uploads` or `/var/lib/portfolio/uploads` |

The default is inside the deployed folder. It survives a deploy only if the deploy leaves alone the files it did not put there.

### The bundled pipeline

`pipelines/azure-pipelines.yml` publishes the site and uploads it over FTPS (`pipelines/templates/ftps-deploy.yml`). It puts `app_offline.htm` in the site folder (the ASP.NET Core Module stops the app), uploads the published files with `overwrite: true`, `clean: false` and `cleanContents: false`, removes `app_offline.htm`, then checks the health URL.

Nothing in that sequence deletes a file the published artifact does not contain. `App_Data/` is git-ignored and `Portfolio.Web.csproj` declares no content item for it, so the published artifact does not carry uploaded pictures, and `App_Data/uploads` is left as it is. **That is a property of those two settings, not of the app.** If you change either to `true`, or switch to a tool that mirrors or cleans the target, the next deploy deletes every uploaded picture. When a connection string is configured the pipeline also writes its own `appsettings.Production.json` into the artifact and uploads it over the server's copy, so set `Uploads__Path` and `Setup__Key` as environment variables on the server, not in that file.

### Any other host

If your deploy replaces the whole site folder, whether by a clean upload, a new container image, a swapped slot or a fresh directory, do not rely on the default. Set `Uploads__Path` to a location outside the deployed folder:

- Windows: `Uploads__Path=D:\data\portfolio-uploads`
- Linux: `Uploads__Path=/var/lib/portfolio/uploads`
- Docker: mount a volume and point at it, for example `-v portfolio-uploads:/data/uploads -e Uploads__Path=/data/uploads`

This repository does not show how a particular platform treats a folder across a slot swap, a scale-out or a restart. Check your host's documentation for which paths persist, and use the check below to confirm.

The app's process identity needs read and write access to the folder; without it, uploads cannot be saved.

### Check that it survives

1. Sign in and upload a photo at `/admin/photo`. Note its address (`/uploads/<name>`), for example from the image on the page.
2. Deploy again, exactly the way you will deploy for real.
3. Open the address. It must still load, and the photo must still show on the site.

If it is gone, the folder is being replaced: move it with `Uploads__Path`.

## Backups and moving a site

Back up two things together: the database and the uploads folder. A database backup alone restores every entry but not the pictures they point at.

The one-file export at `/admin/transfer` is a portable copy of the content, not a backup of the whole site: it lists the picture files it uses but does not contain them. To move a site, copy the uploads folder as well. See [Export and import](new-user-guide.md#export-and-import-backup-and-moving-between-sites).

## The setup key

A fresh deployment has no owner. Set `Setup__Key` (16 or more random characters, on the server only, never committed), open `/setup` once to create the owner account, then remove the key. Details are in the [new user guide](new-user-guide.md#first-run). Set the database connection string the same way, with `ConnectionStrings__Default` as an environment variable, or an uncommitted `appsettings.Production.json` if your deploy does not replace it; never commit real credentials.

## Sign-in keys

Sign-in cookies are encrypted with Data Protection keys. If the host loses the key folder on every restart, you are asked to sign in again and the lockout protection for trusted browsers stops working. The [new user guide](new-user-guide.md#uploaded-photos-and-where-they-live) explains how to keep the keys (on IIS, "Load User Profile" for the application pool; elsewhere, a folder that survives restarts).
