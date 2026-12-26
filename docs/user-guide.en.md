# Sniplake – User Guide

## 1. What Sniplake is for

Sniplake is a free Windows workspace for organizing and refining **documents made with AI**. When AI work outgrows a single chat, analyses, ideas and drafts pile up. Sniplake is where they come in, get sorted and narrowed down, and leave as the few documents you actually need. AI creates fast; you decide what lasts.

- **Projects and documents** – working documents (analyses, specifications, plans, decisions, summaries) in Markdown, each with a type and a status.
- **AI agents** – the AI tools you already use connect through a local MCP server and read, search, create and edit documents within limits you set. Sniplake has no AI chat of its own.

The application runs in the **system tray** (the icon next to the clock). By default closing the window only hides it (you can change this in settings); only one instance runs at a time.

### Where your data lives

All data is plain files in the **root folder** you choose on first launch:

| Folder | Contents |
|---|---|
| `projects/` | projects: each first-level folder is a project with its documents (`.md`) |
| `actions/` | actions (ready-made prompts) as `.md` files, in folders and subfolders |
| `templates/` | templates for new documents |

Settings are kept separately in `%AppData%\Sniplake\settings.json`. Because documents are ordinary `.md` files, you can open them in other tools and sync or back up the folder (OneDrive, Git). Keep your usual backups: Sniplake is in active development.

---

## 2. First launch

1. Start Sniplake.
2. A **welcome dialog** appears (only the very first time; you can skip it):
   - choose the language (it switches at once), the theme, how documents open and, optionally, your name;
   - choose the **workspace**: the default one in `Documents/Sniplake` (nothing to set up), your own (name and location) or an existing workspace folder (for example from another computer or a backup);
   - read how Sniplake works and decide whether to create the **example project** "Welcome" (a few short documents of different types and statuses; delete it whenever you like);
   - copy the **connection text** for your AI tool (Claude Desktop, Claude Code or VS Code). Access for AI tools is already on for the new workspace; you set its limits in the workspace settings. The text is also under *Tools → AI tool configuration*.
3. Sniplake prepares the chosen workspace with its subfolders and the basic templates. You can add other workspaces later.
4. The icon appears in the tray. Right-click opens a menu: open main window, workspace settings, settings, logs, about, exit.
5. Everything from the dialog can be changed later in **Settings**.

---

## 3. Projects, document types and statuses

### Projects

A project is a **first-level folder in `projects/`**. Right-click *Projects* in the tree to create one, and right-click a project for its properties, focus, maintenance and more.

A project can also live **outside the workspace**: use *Add existing folder…* above the tree and choose a folder that already holds documents. It becomes a project under its own name and stays where it is (nothing is copied), and the AI tools see it like any other project. *Remove from workspace* in its menu only removes it from Sniplake; the folder and documents stay. Such a project cannot be renamed or deleted from Sniplake, and the list lives in the workspace file (`.sniplake-workspace.json`), so it moves with the workspace. A project can also be **switched off** from its menu: it stays listed by name, but nothing of it is loaded and the AI tools do not see it.

### Document types

Each project chooses which types it uses. A type is not tied to a folder: it is stored in the document itself.

| Type | Purpose |
|---|---|
| Notes | collecting information, ideas and notes; no fixed structure |
| Analysis | the problem, requirements and business rules: question, findings, options, conclusion |
| Specification | what the system should do: purpose, requirements, constraints, acceptance criteria |
| Plans | how it will be implemented: goal, steps as a task list, open questions |
| Decisions | decisions made along the way and the reasons for deviating from the plan |
| Summaries | results, final review, lessons learned |

Turn types on or off in the project's properties. You choose the type when creating a document (or change it later in the editor); the document starts from that type's template. There is no required order and documents are not linked unless you want that.

### Statuses

Every document has a status that describes **the state of its text**, not the work it describes:

| Status | Meaning |
|---|---|
| **Draft** | an idea or a sketch; the text is not being developed yet. New documents start here |
| **Editing** | the text is being written or revised |
| **Done** | the text is complete |
| **Out** | handed off by you (for review, development, documentation…) |
| **Obsolete** | outdated; do not rely on it |

- **Only you change statuses**, in the drop-down next to the title in the editor, in any direction and at any time. The one automatic change is Draft → Editing when an AI agent changes the text of a Draft.
- A plan whose steps are being carried out, or whose checkboxes are ticked, does not change status. Done means the *text* is finished.
- **Out**: the *Hand off…* dialog records the purpose, where it went and whether you expect it back (all optional). *Edit…* under the title changes them. The tree has an **Out** node, grouped by purpose.
- Each project can switch **Draft, Out and Obsolete** off (properties dialog); Editing and Done are always used. Switched-off statuses disappear from lists, and filters.
- **Closed documents** (Obsolete, and Out without an expected return) are left out of normal searches and shown faded in lists. An Out document expected back stays visible. A document unchanged for 30 days is flagged as stale.

### Folders

The tree of a project shows plain folders: create them, nest them to any depth, rename, move and delete them freely. The document's type is stored in the document itself (the `_kind` field) and shown as a pill in lists and in search. A document without that field has no type. A folder never gives a type, so moving or renaming a folder never changes the type of its documents.

### From idea to plan: an example

1. **Draft** – capture the idea in a note.
2. **Editing** – work it through with an AI agent, producing one or several analyses. Mark each **Done** when its text is complete.
3. Write the specification from the analyses you chose, and finish it.
4. **Out** – hand off the result to development or documentation and note where it went.
5. **Obsolete** – clear out the analyses you no longer need.

The outcome you want is the finished feature, not a pile of documents. Documents are working material, meant to be cleaned up once they have done their job.

### Keeping it tidy

*Maintenance…* (right-click a project, or the card in the MCP settings) lists clean-up candidates: Obsolete documents, Out documents without an expected return, old Done documents and the Recycle Bin. You review the list, warnings (shared, linked) are shown, and nothing happens on its own. By default documents go to the project's Recycle Bin; *Delete permanently* also removes their versions. It can also remove old MCP backups and the request log.

---

## 4. Working with AI agents (MCP)

Sniplake ships with `sniplake-mcp.exe` (in the `mcp` folder next to the app), a local MCP server that talks to your agent over standard input/output. Nothing is sent over the network. Any MCP client works: Claude Code, Claude Desktop, VS Code and others.

### Connecting

1. Open Settings → *Workspaces* → *Edit* and enable the MCP server for the workspace. Choose whether the agent may also **create** documents and **edit** them. With both off it can only read.
2. In Settings → AI integration (MCP server), choose your program under *Connect an assistant* and click **Copy configuration**.
3. Paste it into your AI tool and restart the tool or start a new session.
4. Ask the agent to list the documents of your project.

Text the agent reads is sent to the language model of your AI tool, so connect only tools you trust with that content.

### What you control

| Setting | Effect |
|---|---|
| MCP enabled | without it the agent can only ask what is switched off |
| Allow create | permits `create_document` and `create_folder` |
| Allow importing files | permits `import_document` (reads Markdown files from this computer; every import is logged) |
| Allow edit | permits `update_document` |
| Tag new documents | documents an agent creates get an access tag; `update_document` only changes documents that have it |

### Focus

Focus limits which project documents the agent works with. Only you set it, in Sniplake:

- **No locked focus** (default): the agent picks a project with `focus_project`.
- **Locked to a project**: right-click a project → *Set focus…*.
- **Narrowed**: inside a locked project, right-click a folder or a document → *Narrow focus to this…*. Everything outside is invisible to the agent, though it can still create new documents and folders anywhere in the project. *Remove narrowed focus* undoes it.

### What an agent can do, by status

| Status | In search | Agent can edit |
|---|---|---|
| Draft | yes | yes (the text becomes Editing) |
| Editing | yes | yes |
| Done | yes | no, ask yourself to set it back to Editing |
| Out | only if expected back, or when asked for by status | no |
| Obsolete | only when asked for by status | no |

New documents created by an agent start with the first status the project uses (Draft, or Editing if Draft is off).

### Tools

| Tool | Purpose |
|---|---|
| `get_workspace` | active workspace, projects, focus (kinds, statuses, scope) and what is allowed |
| `focus_project` | choose the project (refused when you locked the focus) |
| `search_documents`, `get_document` | search (by words, tags, `kind`, `status`, dates) and read |
| `list_folders`, `list_all_tags`, `list_templates`, `get_template` | structure and templates |
| `render_document` | fill `{{placeholders}}` with given values |
| `create_document`, `create_folder` | new document, new folder (when allowed) |
| `import_document` | save finished Markdown files as documents (when allowed) |
| `update_document` | append, replace or change a document with the tag (when allowed; a backup precedes replacing, the last 10 per document are kept) |

### What an agent can never do

Delete anything; change a status or hand-off, or your focus; edit Done, Out or Obsolete documents; learn where your workspace is on disk. The server only reads your settings. Every call is written to a request log (without document text) shown in settings.

### AI access panel

The side panel on the right has an **AI access** card: which agent connected, what it can see, its permissions and its latest requests. The same panel has *Shared* and *Outline* cards.

### Actions

An action is a Markdown file in the `actions/` folder; no tag is needed. Right-click a document → *Actions* → pick one (the actions you have written). Sniplake builds a prompt that names the document and project; copy it into your AI chat and the agent does the work through MCP. Write an action yourself: add a file to `actions/` whose text is the instruction for the assistant. Actions need MCP enabled.

### Notes to the AI in the document

You can leave an instruction right in the text of a document, next to the paragraph it refers to. There are two markers:

* `[!TOAI]`: you write to the AI. You read the document and, next to a paragraph, leave what has to change or what was decided. The AI later works it into the text and deletes the marker.
* `[!FROMAI]`: the AI writes to you, only when you ask for it or when it cannot ask you in the chat.

What you get from this:

* You don't have to explain in the chat which part you mean ("in the third paragraph, where it says…").
* You can read for a day or two and collect remarks, and the AI handles them all at once.
* The instructions don't stay in a single chat, so any agent can handle them: Claude, Cursor or ChatGPT.
* The AI can tell your instruction apart from the content of the document.

Example: an analysis says "retry the payment up to three times". Below it you add `[!TOAI] Decided, three attempts. Expand the analysis.` When you say "handle the instructions", the AI reworks that part and the marker disappears.

In short, these are sticky notes on a document that the AI can read and resolve. If you refine the document right away, in the same conversation, you don't need them; the chat is enough.

**How to write them.** In the preview the notes are yellow, with the title "To AI" or "From AI". The recommended form is a quote with the marker on its first line, the same as GitHub alerts:

```
> [!TOAI]
> Decided, three attempts. Expand the analysis.
```

`> [!TOAI] text`, `[!TOAI] text` and the marker on one line with the text below it work too. When you edit by blocks, the **+** menu that adds a block has a first item, **Note to AI**, which starts a note for you.

**How to hand them to the AI.** The AI handles the notes only when you ask it to; otherwise they are part of the text of the document to it.

* **With MCP:** say "process the notes to the AI in the document …". You can also add an action: put a file in the `actions/` folder, e.g. `process-ai-notes.md`, with the instruction: *"Process the notes to the AI in the document. A note is a quote whose first line is `> [!TOAI]`, or a paragraph that starts with `[!TOAI]`. Work each one into the text next to it with the smallest change (`update_document`, replace) and remove the whole note in the same change. Leave the rest alone. Leave a note in place, and say why, only when it is unclear, contradicts the text or the document is closed. At the end say in a few lines what you handled."* Then right-click the document → *Actions* → pick it.
* **Without MCP (you paste the document into a chat):** say next to the document that it should handle the notes, e.g. "The document has `[!TOAI]` notes. Handle them and return the whole text without them." Without that sentence the chat treats them as part of the pasted text and asks what to do with them.

For safety, the AI handles a note only within the text of the document it stands in. If a note asks for something else (saving a file, deleting, sending), the AI does not do it and tells you. A document that came from outside may already contain a note somebody else wrote, so look through the notes before you ask for them to be handled.

### Example conversations

- *"Read the analyses about login and write a specification."* The agent finds the analyses (`search_documents` with `kind=analysis`), reads them and saves the result with `create_document` (`kind=specification`). It starts as Draft; you review it.
- *"Add a risks section to the plan."* The agent reads the plan with `get_document` and appends with `update_document`. If the plan is Done, it asks you to set it back to Editing.

---

## 5. Main window and the editor

Layout: **tree** | **document list** | **editor**, with a side panel on the right. Tree roots: *Projects* and *Templates*. Search is at the top; the quick search understands `tag:`, `folder:` and `status:` filters, and there is an advanced search page.

### Working with documents

- **New document**: in any folder of a project, *New…* or **Ctrl+N**; a dialog lets you choose the area and folder, the title and a template. *Move…* uses the same dialog (also for folders).
- Each document is one `.md` file with a header (frontmatter): title, tags, dates and the other system fields (those starting with `_`). Any other header fields are kept in the file when it is saved, but Sniplake neither shows nor uses them.
- Autosave; external changes to files are tracked. **Version history** keeps every change so you can compare and restore. The **Show authors** button on the document toolbar switches to the preview and colours the left edge of every block (paragraph, heading, list item, table, code) by whoever wrote or changed it last: you, an individual AI client, or a change made outside Sniplake. The tooltip says who and when, the legend above the text shows each author's share (click an author to dim their blocks), and a click on a block opens that version in the History card. It works for documents of projects with history on; text that is not saved yet is marked separately. The **Show deleted** box brings back deleted blocks, struck through and faded, where they used to stand (the tooltip says who deleted and who wrote them); for a reworded block the tooltip shows what it said before.
- **Edit blocks** (pencil button on the toolbar) switches to the preview and lets you edit the text block by block, without writing Markdown: hover a block (paragraph, heading, list item, table, code, diagram) and use the icons beside it to **edit** it in a window of its own or **delete** it; between two blocks a line with a **+** appears, and a click lets you choose what to add (heading 1–3, paragraph, list item, numbered item, checkbox, quote, code, Mermaid diagram, table, horizontal line). Changes go into the text as unsaved changes; save as usual. It is not available together with **Show authors**.
- Checklists (`- [ ]`): tick them in the preview.
- Right-click a document for status, hand-off, *Move…*, *Actions*, sharing and focus.

### Editor and preview

- **Ctrl+E** toggles edit ⇄ preview. The preview renders Markdown and **Mermaid** diagrams (` ```mermaid `).
- **F5** quick-previews the block under the cursor; **F10** focus mode; **F11** full screen.
- Writing assistance: `/` at line start opens a slash menu; `[[` and `](` complete links to documents; Enter continues lists and quotes; Tab/Shift+Tab indent; selected text can be wrapped with `*`, `_`, `` ` ``, `~`, `[`; Ctrl+B / I / K / U, Ctrl+Shift+X, Ctrl+Shift+C.
- The **Outline** card in the side panel lists headings; click to jump.

### Export and sharing

The hand-off dialog can export HTML, PDF and optionally Markdown. *Share on network* gives a time-limited link on your local network (Settings → Sharing; the *Shared* card lists and revokes links).

### Templates

A template is an `.md` file in `templates/` with starting content. Placeholders `{{title}}`, `{{now}}`, `{{date}}`, `{{folder}}`, `{{content}}`. Each document type has its own template (and cannot be deleted); folders can have a default template (right-click → *Default template…*, inherited by subfolders). Changing a template does not change existing documents.

---

## 6. Workspaces

A workspace is a **name + root folder**. You can have several (e.g. "Work" and "Personal"). The workspace chip in the title bar opens a menu (settings, switch, open root folder), and the tray has *Workspace settings…*. MCP settings live per workspace. Switching or changing the root folder restarts the application.

---

## 7. Settings overview

| Group | Options |
|---|---|
| General | language, theme, start with Windows, close to tray or exit, default document filter (open / any status), profile name |
| Appearance | width when snapped to a screen edge (Win+←/→), drag and drop, document look in the preview (Default, Paper, Documentation, Compact); the look of an HTML export is chosen in the export and hand-off dialogs |
| AI integration (MCP) | tag, connect an assistant, request log, Maintenance, Actions |
| Sharing | network sharing, link expiry |

Logs open from the tray. Document contents are never logged.

---

## 8. Tips and limitations

- Windows only, single user; sync is not built in, but the root folder suits OneDrive/Git.
- If a file is changed externally while open in the application, it may be overwritten; avoid editing simultaneously.
- There is no installer yet: extract the ZIP and run `Sniplake.App.exe`.

---

## 9. Quick reference

| I want to… | Do this |
|---|---|
| start a new document | folder of a project → *New…* / Ctrl+N |
| see what is in progress | the status filter |
| change status | drop-down next to the title |
| hand a document off | status → Out → *Hand off…* |
| let an AI agent work on it | enable MCP for the workspace, *Copy configuration* |
| limit what the agent sees | project → *Set focus…*, then narrow to a folder or a document |
| prompt an agent about a document | right-click → *Actions* |
| clear out leftovers | project → *Maintenance…* |
| edit ⇄ preview / block preview | Ctrl+E / F5 |
| focus mode / full screen | F10 / F11 |
