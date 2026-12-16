# Zomboid Manager – Publish & Auto-Update

No installer. **Distribute the EXE only** — the UI is embedded and settings live in AppData.

- Repo: https://github.com/Vuscoo/zomboidmanager
- Settings: `%LocalAppData%\ZomboidManager\config.json`
- UI cache: `%LocalAppData%\ZomboidManager\ui\`

## Release via GitHub Actions (recommended)

Releases are built and published by the **Publish Windows release** workflow. It releases the exact commit it runs on, so prepare the version and changelog first, commit, then dispatch it.

### 1. Prepare

1. Bump all three version fields in `ZomboidManager.csproj`:

   ```xml
   <Version>1.2.2</Version>
   <FileVersion>1.2.2.0</FileVersion>
   <InformationalVersion>1.2.2</InformationalVersion>
   ```

   Use a stable `major.minor.patch` version. The in-app updater compares the assembly version (from `<Version>`).

2. Add or update the newest `## vX.Y.Z (unreleased)` section at the top of `CHANGELOG.md`:

   ```markdown
   ## v1.2.2 (unreleased)

   ### New
   - ...
   ```

   The workflow uses exactly this section as the GitHub release notes. Before dispatching, replace `(unreleased)` with the release date (for example `## v1.2.1 — 2026-12-15`); other heading suffixes such as `## v1.0.9 — Big Update` are also fine. The section must not be empty.

3. Commit and push to `main`.

### 2. Run the workflow

GitHub → **Actions** → **Publish Windows release** → **Run workflow** → branch `main`.

The workflow:

- verifies that `Version`, `FileVersion` and `InformationalVersion` agree
- extracts the `## vX.Y.Z` changelog section
- runs the C# and JavaScript test suites (Node.js 22+ with the runner's Edge/Chrome)
- publishes the self-contained `win-x64` single-file EXE
- creates tag `vX.Y.Z` and a GitHub release with `ZomboidManager.exe`
- marks the release as latest

Re-running the workflow for the same version deletes and recreates that release and tag.

> The workflow publishes to the repository it runs in, and the in-app updater checks `Vuscoo/zomboidmanager`, so releases must run in this repository.

### 3. Verify

1. The workflow run is green.
2. The GitHub release has tag `vX.Y.Z`, asset `ZomboidManager.exe`, and is marked **Latest**.
3. Download the EXE and open **Properties → Details**: File version is `X.Y.Z.0`; product version starts with `X.Y.Z` (the SDK appends `+<commit>`).
4. From an older official build, open **Help → Update** (or relaunch and accept the startup prompt). The update must install and the app must report the new version.

> v1.1.1 and v1.2.0 were published only in the catgirl3d fork. Those builds check the fork and need this EXE installed manually once; official builds up to v1.1.0 update automatically.

Signing is not part of the workflow; the published EXE is unsigned.

### 4. If something is wrong

Fix forward: bump the patch version, add the changelog section, commit, and run the workflow again.

The updater only accepts versions greater than the current one (`Updates/AppUpdater.cs`), so:

- re-releasing the same version will not reach clients that already installed it
- a higher version is the only real rollback for users

To stop offering a bad release:

```powershell
gh release delete vX.Y.Z --yes --cleanup-tag --repo Vuscoo/zomboidmanager
```

This removes the release and its tag, so the updater no longer sees it. Clients that already updated stay on that version. Deleting a release and tag is destructive: confirm the exact version and repository before running the command.

If the tag still exists after cleanup:

```powershell
git push origin ":refs/tags/vX.Y.Z"
```

Do this only after confirming the tag is not needed.

## Manual release (fallback)

Use the same version bump and `CHANGELOG.md` section as above, then build and upload the EXE locally.

### Build

```powershell
dotnet publish ZomboidManager.csproj -c Release -o "dist\ZomboidManager"
```

Optional EXE-only zip:

```powershell
Compress-Archive -Path "dist\ZomboidManager\ZomboidManager.exe" -DestinationPath "dist\ZomboidManager-X.Y.Z.zip" -Force
```

Result: one self-contained `ZomboidManager.exe`. That file is enough for distribution and auto-updates.

### Create the GitHub release by hand

1. GitHub → **Releases** → **Draft a new release**
   - Tag: `vX.Y.Z` (must match the version)
   - Asset: **`ZomboidManager.exe`** (not the whole folder)
   - Publish

Create `release-notes.md` with only the `## vX.Y.Z` section from `CHANGELOG.md` — the Actions workflow extracts this section automatically, but the manual path does not. Then:

```powershell
$sha = git rev-parse HEAD
gh release create vX.Y.Z "dist\ZomboidManager\ZomboidManager.exe" --title "Zomboid Manager vX.Y.Z" --notes-file release-notes.md --target $sha --repo Vuscoo/zomboidmanager
```

## Users

1. Download `ZomboidManager.exe` once and run it.
2. After that, update from inside the app (**Help → Update**).

> Auto-update reads the latest release from `Vuscoo/zomboidmanager` and replaces the EXE in place. Settings under `%LocalAppData%\ZomboidManager\` are preserved.
