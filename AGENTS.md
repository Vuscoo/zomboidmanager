# Guidelines for AI Agents

## 1. Changelog Discipline

- **Always update `CHANGELOG.md`** when adding or materially changing an important user-facing feature, behavior, or fix.
- New entries go into the newest `## vX.Y.Z (unreleased)` section at the top of the file. Sections are ordered newest first. If no unreleased section exists, create one for the next version.
- When a release is cut, replace `(unreleased)` with the release date, for example `## v1.2.1 — 2026-12-15`. The release workflow uses exactly that section as the GitHub release notes, so it must not be empty.
- Entries are user-visible release notes, not an activity log. Describe what changed for users; do not add internal refactors, formatting-only changes, or test-only changes.
- While a feature is still unreleased, adjust its own bullet to the final behavior instead of adding an entry for every iteration. Once a feature has shipped, later fixes get their own entries.
- Before finishing any serious change, compare the final diff with `CHANGELOG.md` and make sure every important user-facing change is covered.

## 2. Project Context

- Zomboid Manager is a .NET 10 WinForms app with an embedded WebView2 UI. The UI is packed into the EXE; runtime settings live under `%LocalAppData%\ZomboidManager\`.
- Main project: `ZomboidManager.csproj`. Tests: `ZomboidManager.Tests/ZomboidManager.Tests.csproj`.
- Build: `dotnet build ZomboidManager.csproj`. Test: `dotnet test`. Release: follow `PUBLISH.md`; releases are published by the **Publish Windows release** workflow.
- `wwwroot/css/tokens.css` and `UI/AppColors.cs` hold the shared design standards and are generated. Do not edit them by hand; use their names instead of literal colors, font sizes, or shadows.
- Keep changes surgical and follow the existing code and naming conventions. Do not commit plans, drafts, or internal working notes.
