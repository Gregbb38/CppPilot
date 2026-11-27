# CppPilot 1.13.5

CppPilot 1.13.5 improves the extension interface and makes Codex and Claude
activity easier to follow while they work.

- Home has clearer action cards, vector icons, and spacing that fits narrow
  Visual Studio tool windows.
- Tool activity appears in compact, collapsible cards with a translated action,
  the provider, and relevant file names. Expand a card to inspect and copy its
  command or tool details.
- Buttons have consistent hover and keyboard focus feedback in light and dark
  themes.
- File summaries preserve complete C++ file extensions. Older activity cards
  are removed first when the transcript reaches its activity budget.
- New regression tests cover provider actions, translations, accessibility,
  opening and closing details, conversation order, and activity eviction.

Available for Visual Studio 2022+ and Visual Studio 2019.
