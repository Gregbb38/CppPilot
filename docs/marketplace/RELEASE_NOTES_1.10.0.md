# CppPilot 1.10.0

CppPilot 1.10.0 gives Codex and Claude a clearer view of your C++ work in
Visual Studio: the settings your projects are really built with, the code as it
is in the editor, and a way to show you the code they are talking about.

## What's new

- **Project settings for the AI.** The new `project_settings` tool gives the AI
  the include directories, preprocessor definitions, C and C++ standards,
  toolset, warning settings, runtime, and linked libraries of a C++ project, as
  Visual Studio evaluates them for the active configuration, including values
  inherited from property sheets. The AI no longer has to guess them from the
  `.vcxproj` file.
- **The editor, not just the disk.** The AI now sees whether the active document
  has unsaved changes and what you have selected, and can read open documents as
  the editor shows them, including what you have not saved yet.
- **Show me the code.** Ask the AI to show you a function or an error, and it
  opens the file in the editor at the right line. It never changes files, and it
  refuses solution, project, and binary files.

## What's improved

- Explanations of build errors and warnings, crash analyses, and fix summaries
  are now written in the language of Visual Studio. They were often in English.
- Tables in AI answers are shown as aligned columns in results and in the chat,
  instead of raw `| a | b |` lines.
- In a folder opened without a solution, such as a CMake folder, CppPilot
  explains how to build with **Build > Build All** and then check the errors,
  instead of showing an internal error.

CppPilot 1.10.0 supports Visual Studio 2022 and later. A separate package is
available for Visual Studio 2019.
