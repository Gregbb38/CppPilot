# CppPilot 1.13.6

CppPilot 1.13.6 refreshes the extension interface, makes Codex and Claude
activity easier to follow, and brings the AI chat to the CppPilot Cloud plans.
It includes the changes prepared for 1.13.5.

- **Fix from the editor.** On a C or C++ line with an error of the latest
  build, the light bulb (Ctrl+.) offers **Fix with CppPilot**: CppPilot fixes
  that error and rebuilds its project to verify it.
- **AI chat with CppPilot Cloud.** The Free and Pro plans now include the AI
  chat; each message uses part of the plan's AI allowance, like the other
  actions.
- **Activity cards.** Tool activity appears in compact, collapsible cards with
  a translated action, the provider, and relevant file names. Expand a card to
  inspect and copy its command or tool details.
- **Refreshed Home.** Clearer action cards, vector icons, and spacing that fits
  narrow Visual Studio tool windows.
- **Chat that stays on the latest message.** Resizing the CppPilot window keeps
  the latest message in view, unless you had scrolled up to read.
- **Translated chat.** Your name in the chat and the lines that show the model
  and the start of Codex or Claude follow the CppPilot interface language.
- **Readable in every theme.** The disabled Send button is readable in the
  Visual Studio 2019 Dark theme, and the persistent permissions list follows
  the Visual Studio theme. Buttons have consistent hover and keyboard focus
  feedback in light and dark themes.
- **Home and settings open at their top.** Home opens at its top after a chat,
  and AI CLI Settings no longer opens at the position Home was scrolled to.
- **Clearer Cloud messages.** Choosing CppPilot Cloud during a chat turn now
  checks the plan again and shows the usual message instead of a raw error.

Available for Visual Studio 2022+ and Visual Studio 2019.
