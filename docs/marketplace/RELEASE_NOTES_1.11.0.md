# CppPilot 1.11.0

CppPilot 1.11.0 analyzes crash dumps and gives Codex and Claude a clearer view of
your C++ work in Visual Studio: the settings your projects are really built with,
the code as it is in the editor, and a way to show you the code they are talking
about.

## What's new

- **Continue in chat.** Every result (an error explanation, a review, a crash
  analysis...) now has **Continue in chat**: ask follow-up questions in a new
  conversation that already knows the result.
- **Project and solution analysis.** Right-click the solution or a project and
  choose **CppPilot > Analyze Solution**, **Analyze Selected Project**, or **Build
  Performance and Modernization**. CppPilot finds settings that are inconsistent
  (Release building a Debug project, mismatched runtime libraries, shared
  intermediate directories), accidental (include directories that drop inherited
  values, absolute paths, per-file overrides), slow (no parallel compilation, no
  incremental linking), or outdated, with the line to change. The AI confirms and
  explains each one, and can fix the project files for you.
- **Crash dump analysis.** Choose **Analyze Crash Dump...**, pick a dump file and
  the folders that contain the program's `.pdb` files. CppPilot opens the dump in
  the native debugger with these symbols and explains the crash from the recorded
  call stack, arguments, and local variables. Your symbol path is restored when
  debugging stops, and the folders are remembered for next time.
- **Project settings for the AI.** The AI can read the include directories,
  preprocessor definitions, C and C++ standards, toolset, warning settings,
  runtime, and linked libraries of a C++ project, as Visual Studio evaluates them
  for the active configuration, including values inherited from property sheets.
- **The editor, not just the disk.** The AI now sees whether the active document
  has unsaved changes and what you have selected, and can read open documents as
  the editor shows them, including what you have not saved yet.
- **Show me the code.** Ask the AI to show you a function or an error, and it
  opens the file in the editor at the right line. It never changes files, and it
  refuses solution, project, and binary files.

## What's improved

- CppPilot no longer includes telemetry, not even optional: it sends nothing to
  its publisher.
- Explanations of build errors and warnings, crash analyses, and fix summaries
  are now written in the language of Visual Studio. They were often in English.
- Tables in AI answers are shown as aligned columns in results and in the chat,
  instead of raw `| a | b |` lines.
- In a folder opened without a solution, such as a CMake folder, CppPilot
  explains how to build with **Build > Build All** and then check the errors,
  instead of showing an internal error.

CppPilot 1.11.0 supports Visual Studio 2022 and later. A separate package is
available for Visual Studio 2019.
