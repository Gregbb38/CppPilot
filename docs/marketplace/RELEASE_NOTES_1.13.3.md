# CppPilot 1.13.3

CppPilot 1.13.3 lets Codex and Claude debug with you: they read values while the
program is paused, manage breakpoints, step through the program, and inspect its
threads and modules. Every action that changes how the program runs or stops
needs your approval.

## What's new

- **Read values while paused.** The AI evaluates a variable, a member, an array
  element, or a comparison, in the current frame or a caller's frame, with its
  members. Expressions that could change the program (assignments, increments,
  function calls, `new`, `delete`) are refused, and your current frame is
  restored.
- **Breakpoints.** The AI lists the breakpoints, and sets or removes one, with an
  optional read-only condition, after you approve it in Visual Studio.
- **Step through the program.** After you approve it, once or until the request
  ends, the AI continues, steps over, into, or out of a function, or breaks into
  the running program, then gets the new location. It never starts or stops
  debugging.
- **Threads and modules.** The AI lists the threads of the paused program with
  the top of their call stacks, for hangs and deadlocks, and the loaded modules
  with their version and whether their symbols are loaded, when a breakpoint is
  not hit.
- **Code outline.** The AI gets the namespaces, classes, functions, and variables
  of a file of the solution with their lines, from Visual Studio's code model.
- **Includes.** The AI finds the file an `#include` names, searched as the
  compiler does for the project and the active configuration, with the
  directories searched in order.

## Also new

- **Guides and getting started.** The Marketplace page and the extension's
  details link to [cpppilot.com](https://cpppilot.com), its
  [getting started guide](https://cpppilot.com/get-started), and its
  [guides to common MSVC errors](https://cpppilot.com/errors).

## Fixed

- **Links in AI answers.** A link to a file the AI names alone or by part of its
  path, such as `PatientData.h`, opens it wherever it is in the solution or the
  workspace, at the line it names or, when the file has changed since, at its
  last line. A link that cannot be opened is reported in the status bar and no
  longer replaces the conversation with an error.

For the chat improvements of 1.12.4 (writing while the AI works, answering its
questions), see the [1.12.4 release notes](RELEASE_NOTES_1.12.4.md).
