# CppPilot 1.14.1

CppPilot 1.14.1 fixes a Visual Studio 2026 crash and adds a way to report a
problem from Visual Studio.

- **Visual Studio 2026 crash fixed.** Moving the mouse over a CppPilot result,
  such as a review, could close Visual Studio 2026: WPF ended Visual Studio
  while looking for the text under the mouse. Results and the chat no longer
  look for it. Their text can no longer be selected with the mouse or the
  keyboard; **Copy** copies the whole result or conversation, and links still
  open their file or page. Screen readers read results by paragraph and link
  instead of by line.
- **Report a problem.** **Report a problem...**, in More actions and on Home,
  shows the CppPilot, Visual Studio, Windows and AI CLI versions, and opens a
  new issue in the GitHub repository or an email to contact@cpppilot.com with
  them filled in. CppPilot copies its diagnostics to the clipboard, so you can
  remove anything private before you paste them.

Available for Visual Studio 2022+ and Visual Studio 2019.
