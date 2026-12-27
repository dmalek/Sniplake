# Sniplake

A free cross-platform desktop app (Windows, Linux, macOS) for organizing and refining documents created with AI ("from AI output to documents that last": many in, few out). The core is **projects** with documents (types: Notes, Analysis, Specification, Plans, Decisions, Summaries; statuses Draft, Editing, Done, Out, Obsolete; dashboard, topics derived from folders, version history, Maintenance). Documents are plain Markdown (`.md`) files in a local root folder. Sniplake has no AI chat of its own: AI tools connect through the local MCP server (`sniplake-mcp`) and read, search, create and edit documents within limits the user sets per workspace (off / read-only / write, focus on a project, folder, document or topic, a call log). **Actions** are ready-made prompts for a document that the user pastes into an AI chat.

Also included: the editor (writing assistance, Mermaid, focus mode, outline), sharing on the local network, multiple workspaces, an EN/HR UI. It runs in the system tray.

**The code is the source of truth.** The plans and implementation-status documents have been removed; `docs/` only holds the user guides (`user-guide.md`, `user-guide.en.md`). Before changing an area, read the existing code and tests for it, and if something looks wrong or unclear, ask before deviating.

All features are implemented. There is no installer: a release is a self-contained ZIP per runtime (`publish\Sniplake-x.y.z-<rid>.zip`, rid = `win-x64`, `linux-x64`, `osx-x64`, `osx-arm64`) built by `dotnet publish src/Sniplake -p:PublishProfile=<rid>` (profiles in `src/Sniplake/Properties/PublishProfiles`; the `PublishMcpServer` target puts the single-file `sniplake-mcp` into the `mcp\` folder; `Assets\mermaid` ships next to the app).

Key points for working here:

- Building the whole solution while `sniplake-mcp` is running locks `Sniplake.Mcp\bin\Debug`; use `-c Release` then.
- Only the user changes a document's status (`_status`) and hand-off fields (`_outFor`, `_outTo`, `_outReturn`), in Sniplake. MCP only reads them; the one automatic change is Draft → Editing when text is changed through `update_document`. Statuses: `DocumentStatus` (Draft, Editing, Done, Out, Obsolete).
- `.sniplake/out-suggestions.json` in a workspace's root folder is the only exception to the rule "nothing user-specific in the root folder" (input assistance only).
- A narrowed MCP focus (folder, document or topic; the kind is in `McpFocusedScopeKind`) is set only in Sniplake; the server only reads it.
- The topic of a project document is derived from its path (`Note.Topic`: the name of the folder the document lies in directly, below the kind folder; literal name, case-insensitive match) and is never stored. The UI says "topic".

## Technology

- .NET 11, Avalonia 12, C# (nullable enabled, implicit usings)
- App: Avalonia (Avalonia.AvaloniaEdit, Avalonia.Controls.WebView for the Markdown preview and Mermaid diagrams; Mermaid.js in `Assets\mermaid`), CommunityToolkit.Mvvm (in `Sniplake.ViewModels`)
- Core: Markdig, YamlDotNet
- MCP server (`Sniplake.Mcp` only): `ModelContextProtocol` (the official C# SDK), `Microsoft.Extensions.Hosting`
- Tests: xUnit
- Windows, Linux and macOS, single user.

Do not add NuGet packages outside this list without asking.

## Solution structure

```
Sniplake.sln
src/Sniplake.Core/         logic and models, NO dependency on Avalonia
src/Sniplake.ViewModels/ view models (no UI framework dependency)
src/Sniplake/             Avalonia app: Views (.axaml), Controls, Editor, Preview
src/Sniplake.Mcp/          local MCP server (stdio, sniplake-mcp); references only Sniplake.Core
tests/Sniplake.Core.Tests/ xUnit tests for Core
tests/Sniplake.Mcp.Tests/  xUnit tests for the MCP server (including security and architecture tests)
tests/Sniplake.ViewModels.Tests/ xUnit tests for the view models
docs/                      user guides (HR and EN)
www/                       website
```

## Commands

```
dotnet build
dotnet test
dotnet run --project src/Sniplake
```

## Conventions

- **Terminology: "document" everywhere.** The user interface (texts in `Strings.en.json`/`Strings.hr.json`, user documentation), the MCP server (`search_documents`, `get_document`, `create_document`, `update_document`, `render_document`, `import_document`, `list_templates`...) and the code (`Document`, `DocumentRepository`, `DocumentService`, `DocumentIndex`...) all say "document". **Actions** are Markdown files in the `actions/` folder; every file there is an action, no tag is needed. Kept on purpose: the kind `DocumentKind.Note` (key `note`) and the `note` field of the `get_workspace` answer, which is a remark and not a document. `DocumentStatus` is the enum, `DocumentStatusField` reads and writes it in a document's header; likewise `DocumentKind` and `DocumentKindField`.
- Code, names and comments in English. UI texts are never hardcoded: keys in `Sniplake.Core/Localization/Strings.en.json` (default) and `Strings.hr.json`; in code `Loc.T("key")` / `Loc.F("key", args)`, in XAML `{loc:T key}`. Every new key goes into both files (a test checks this).
- `Sniplake.Core` and `Sniplake.ViewModels` must not reference Avalonia or the Windows API; anything platform-specific goes into `src/Sniplake`.
- Services through interfaces and dependency injection, for testability.
- File operations async where it makes sense; the UI is never blocked.
- Win32 calls via `LibraryImport`/`DllImport` in separate, clearly named classes.
- Small, focused classes; no "Helper"/"Utils" dumping grounds.

## Data rules

- A workspace's root folder has the subfolders `projects/`, `templates/`, `actions/` (constants in `RootFolderService`) and a hidden `.sniplake/`.
- A project from elsewhere (external) keeps its `.sniplake-project.json`, `.history` and `.recycle-bin` in `projects/.external/<name>_<id>/` (`ProjectLocations.DataFolderOf`), never in its own folder, so that folder holds only documents.
- Unknown frontmatter fields in notes are **preserved** on save.
- Settings live in `%AppData%\Sniplake\settings.json`, never in the root folder.

## Security (mandatory)

- `Sniplake.Mcp`: secret fields are never available (the `secret` field type is an ordinary text field in notes); tool responses (neither successful ones nor errors) never contain the physical path of the root folder or `settings.json` (`NoPathLeakTests`); do not pass file errors on as exception text; the server does not write `settings.json` and does not use `SettingsService`; stdout is reserved for the protocol (logs only to stderr, without note content). `ArchitectureTests` fails if the server calls destructive Core methods or touches forbidden types (`SettingsService`, sharing); do not change the list of forbidden calls without explicitly agreeing it with the user.

## Way of working

- Work in small steps; after each step the code must build and the app must run.
- Before finishing a step, run `dotnet build` and `dotnet test` and fix errors.
- Write unit tests for logic in `Sniplake.Core`.
- At the end of a step, briefly describe what was done and how to verify it manually.
- Every improvement (new feature, behavior change, bug fix) is recorded under **Unreleased** (Added / Changed / Fixed / Removed), in the same step in which it is made, in `src/Sniplake/CHANGELOG.md` (the app, plus Core, ViewModels, MCP, docs). Changes only in `www/` (the website) are not recorded in any changelog.
- When the version number is bumped (app, web), in the same step rename **Unreleased** in that app's changelog to `[x.y.z] - date` (today's date) and add an empty **Unreleased** above it. If the version was bumped manually, the user will say so; then compare `git log` with the changelog and fill in what is missing.
- The app version (`<Version>` in `Sniplake.csproj`) must be the same in `Sniplake.Core`, `Sniplake.ViewModels` and `Sniplake.Mcp`: when it changes in the app, set the same `<Version>` in their `.csproj` files in the same step. Likewise update the version on the website in the same step: `www/download/index.html` (version label, "current release" text, names and URLs of the ZIPs `Sniplake-x.y.z-<rid>.zip`) and the example ZIP name in the comment in `Sniplake.csproj`; also add the new release to `www/changelog/index.html` (summary from `src/Sniplake/CHANGELOG.md`, newest on top); when MCP tools, their parameters or the rules per status change, also update `www/docs/index.html`; afterwards `grep` for the old version across `www/` and `src/` so nothing is left behind.
- Communicate with me in Croatian.
