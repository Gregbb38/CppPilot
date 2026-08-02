# Changelog

All notable changes to CppPilot are documented here.

## 0.6.18 - 2026-08-02

- Add a separately packaged Visual Studio 2019 VSIX built against SDK 16.x from
  the shared feature code.
- Register the VS2019 package independently, attach it to the visible Extensions
  menu, and bundle Newtonsoft.Json for compatibility with the older host.

## 0.6.13 - 2026-08-02

- Add Codex CLI settings with path, source, version, authentication, test, rescan,
  and change controls.
- Ignore invalid saved CLI paths, prefer complete Windows bundles, and cache editor
  extension discovery away from the Visual Studio UI thread.

## 0.6.12 - 2026-08-01

- Limit crash suggestions and current-file reviews to active C++ source files.
- Show build and review commands only when their required Visual Studio context is available.
- Use Visual Studio theme brushes throughout the tool window, including high-contrast themes.
- Add a confirmed **Clear local data** action for conversations, pasted images, and logs.
- Add deterministic NuGet restore, release automation, and regression tests for C++ context and data cleanup.

## 0.6.11 - 2026-08-01

- Prepare the VSIX and Marketplace metadata for preview publication.
- Add the CppPilot icon and privacy notice.
- Direct missing Codex CLI users to the official installation guide.
