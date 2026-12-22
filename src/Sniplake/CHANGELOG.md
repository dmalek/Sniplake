# Changelog

All notable changes to Sniplake (`src/Sniplake`, plus Core, ViewModels, MCP and docs) are recorded in this file.
Format based on [Keep a Changelog](https://keepachangelog.com/); versions follow `0.x.y`.

New entries go under **Unreleased**; on release, rename that heading to the version and date and add a fresh **Unreleased** above it.

## [Unreleased]

### Added

- Looks for rendered documents: Default, Paper (serif, narrow column), Documentation (tinted quotes, striped tables) and Compact. A setting in Appearance chooses the look of the preview; the export and hand-off dialogs offer the look of an HTML file (shown when HTML is chosen). Described in the user guides.

### Changed

- MCP: `get_template` without a folder now works without a project in focus, as templates belong to the workspace: a named template is read as it is, otherwise the template of the kind (or the default one) is returned. With a folder, a focused project is still required.

## [0.9.0] - 2026-12-22
