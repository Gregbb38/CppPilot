# CppPilot 1.7.8

CppPilot 1.7.8 improves branch reviews, Git Changes, and chat navigation.

## What's improved

- Recognize an exact fork from a locally tracked release branch as the branch
  review base. Ambiguous Git histories still ask you to choose a base.
- Keep the parent selection dialog in front of Visual Studio when a choice is
  required.
- Generate a draft commit message beside Review with CppPilot in Git Changes.
  Staged changes take priority, and the draft preserves edits made during
  generation.
- Keep Home, New chat, Delete, and the conversation picker visible while the
  chat transcript scrolls.

CppPilot 1.7.8 supports Visual Studio 2022 and later. A separate package is
available for Visual Studio 2019.
