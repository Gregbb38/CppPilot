# Release validation

Run the complete Windows validation from a Developer PowerShell prompt:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Test-Release.ps1
```

Use `-NoRestore` after a successful locked dependency restore. The command builds
both VSIX variants, runs the regression suite, and validates the contents of both
packages. GitHub Actions runs the same package checks for every branch and pull
request.

While developing, run only the regression tests whose names contain a given text
(case-insensitive, comma-separated), or list every test name:

```powershell
dotnet run --project tests/CppPilot.Tests/CppPilot.Tests.csproj -c Release -- --only Usage,Telemetry
dotnet run --project tests/CppPilot.Tests/CppPilot.Tests.csproj -c Release -- --list
```

A filter that matches no test fails instead of reporting success. Always run the
complete validation before a release.

## Automated coverage by release

| Release | Automatically checked |
| --- | --- |
| 1.1 | Git snapshots, separation of pre-existing changes, guarded restore, new-file backup, and chat persistence |
| 1.2 | shared styles, primary/secondary states, responsive actions, Home navigation, single-page scrolling, and chat scroll retention |
| 1.3 | model validation, persistence, catalog parsing/deduplication, custom models, and command-line propagation |
| 1.4 | MSVC/MSBuild parsing, Error List normalization, deduplication, project scoping, fix-all batching, state tracking, and verification isolation |
| 1.5 | Visual Studio locale selection, manual override, English fallback, all supported language choices, and representative translations in French, German, Italian, and Spanish |
| 1.6 | Git Changes button recognition, real WPF injection, idempotence, preservation of the commit editor, localized review prompts, native uncommitted scope, crash preference migration, and notification action routing |
| 1.7 | Claude Code discovery and capability checks, provider selection and isolation of sessions and models, Claude and Codex command profiles, hosted Claude permission round trips, Codex app-server approvals, remembered permission scopes and revocation, process cleanup, bounded CLI output, branch review base detection and parent selection, and commit-message context |
| 1.8 | AI CLI request contract for every operation and both providers through the production protocols, app-server approvals, turn failures, cancellation, transport-only Codex compatibility, provider-named empty responses, translation coverage, editor selection normalization, selection prompts, code-editor command placement, and composed or drafted chat messages |

The VSIX package tests additionally verify stable identities, version synchronization,
Visual Studio edition/range declarations, amd64 requirements for VS2022+, the
VS2019 packaging contract, generated package definitions, bundled dependencies,
licenses, privacy information, release notes, and extension assemblies.

## Manual smoke tests that remain necessary

Automated tests cannot host Visual Studio's proprietary UI or emulate a real
debugger session. Before publishing, perform these short checks on each Visual
Studio family that is available:

1. Install the VSIX and verify that **CppPilot Home** opens.
2. Open **Git Changes**, confirm **Review with CppPilot** is visible, and start a review.
3. Produce one C++ build error, open the Error List, and verify **Fix with CppPilot**.
4. Open AI CLI Settings and verify provider, model, language, and crash-notification
   persistence with both Codex and Claude.
5. Trigger a native exception or `__debugbreak()`, then test **Analyze crash** and
   **Don't show again**.
6. Send two chat messages while scrolled upward and verify that the reader position
   is preserved.

Visual Studio 2019 is compiled against the 16.x SDK and its completed VSIX is
structurally validated on every CI run. This catches source, dependency, manifest,
and packaging regressions, but it does not claim runtime UI validation inside the
VS2019 IDE. A real VS2019 smoke run is still required before describing that
variant as fully runtime-tested.
