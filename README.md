# Sniplake

**From AI output to documents that last.**

Sniplake is a free desktop workspace for Windows, Linux and macOS for organizing and refining AI-assisted documents. When AI work outgrows a single chat, analyses, ideas and drafts pile up. Sniplake is where they come in, get sorted and narrowed down, and leave as the few documents you actually need. AI creates fast; you decide what lasts.

It is for people building bigger things with AI: software, specs, research. Website and download: [sniplake.com](https://sniplake.com). Current version: 0.9.0 (see [CHANGELOG.md](src/Sniplake/CHANGELOG.md)).

## The idea: many in, few out

1. **Bring it in** – collect AI-generated documents and organize them in one workspace.
2. **Refine the work** – review and edit them, and return them to your AI agents for further analysis and improvement. Repeat as needed.
3. **Keep the result** – consolidate useful information into the documents you actually need, hand them off when ready and clear out temporary material. Cleanup is always your decision.

There is no rigid method and no need to change how you already work.

## Documents, types and statuses

- **Projects** hold documents. Each project chooses which **document types** it uses: Notes, Analysis, Specification, Plans, Decisions, Summaries. Templates give new documents a useful starting point.
- Every document has a **status** that describes its text, not the work it describes: **Draft** (idea or sketch), **Editing** (being written), **Done** (text complete), **Out** (handed off, with purpose, destination and whether it is expected back) and **Obsolete** (outdated). Each project can switch Draft, Out and Obsolete off. Only you change statuses.
- Closed documents stay out of searches and fade in lists, and stale ones are flagged.
- **Topics** are derived from folders, **version history** keeps every change, and search covers content, names, types, tags and status.
- A **Maintenance** dialog helps clear out leftovers, always by your decision.
- Documents are plain Markdown (`.md`) files stored locally, so any other Markdown tool can open them.

## Working with AI agents

Sniplake has no AI chat of its own. The AI tools you already use (any MCP-compatible client, such as Claude) connect to a **local MCP server** (`sniplake-mcp`) and work with your documents.

An agent can read, search, create and edit the documents you made available to it. It cannot change statuses (the only exception: editing a Draft turns it into Editing), edit Done, Out or Obsolete documents, rename or delete anything, or see secret fields.

You set the limits, per workspace:

- MCP on or off, limited to reading, or allowed to create and edit.
- A **focus** on one project, folder, document or topic. Everything outside it is invisible to the agent, and only you can change it.
- Several agents can share the workspace under the same rules.
- A log of every call, without the content of your documents.

**Actions** are prompts you write yourself as Markdown files in the `actions/` folder. Right-click a document, pick an action, and Sniplake builds a prompt that names the document, which you paste into your AI chat. The agent does the work through MCP.

## Also included

Smaller features that support the main workflow:

- **Editor** – Markdown with writing assistance, Mermaid diagrams, focus mode and an outline panel.
- **Sharing** on the local network, **workspaces**, light/dark theme, English and Croatian UI.

## Data

Everything lives in a root folder you choose, with the subfolders `projects/`, `templates/` and `actions/` (your own prompts). Application settings are stored separately in `%AppData%\Sniplake\settings.json`, never in the root folder, so the root folder can be backed up or synced as you like.

## Building and running

Requires the .NET 11 SDK (Windows, Linux or macOS; on Windows also the WebView2 runtime). Built with [Avalonia](https://avaloniaui.net/) 12, [CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet), AvaloniaEdit, Markdig and the official [ModelContextProtocol](https://github.com/modelcontextprotocol/csharp-sdk) C# SDK.

```
dotnet build
dotnet test
dotnet run --project src/Sniplake
```

While `sniplake-mcp` is running it locks `src/Sniplake.Mcp/bin/Debug`; in that case build with `-c Release`.

## Project structure

```
src/Sniplake.Core/         logic and models, no Avalonia or Windows API dependencies
src/Sniplake.ViewModels/   view models, no UI framework dependency
src/Sniplake/              Avalonia app: views, controls, editor, preview, tray
src/Sniplake.Mcp/          local MCP server (sniplake-mcp), references only Core
tests/Sniplake.Core.Tests/       xUnit tests for Core
tests/Sniplake.Mcp.Tests/        xUnit tests for the MCP server (including security and architecture tests)
tests/Sniplake.ViewModels.Tests/ xUnit tests for the view models
docs/                      user guides
www/                       project website
```

User guides: [English](docs/user-guide.en.md), [Croatian](docs/user-guide.md).

## Status

All features are implemented. There is no installer; Sniplake is distributed as a self-contained ZIP per platform (`win-x64`, `linux-x64`, `osx-x64`, `osx-arm64`) that runs straight from a folder.

## License

[MIT](LICENSE)
