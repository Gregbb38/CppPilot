# CppPilot 1.7.5

CppPilot 1.7.5 improves branch reviews and makes long-running CLI activity easier
to follow.

## What's improved

- Detect the parent of a branch from its Git history and the tracked remote's
  default branch, independently of branch naming.
- Select a tag at the branch's actual fork commit when it is the review base,
  even after topic branches have been merged and updated.
- Avoid assigning a parent to the repository's default branch, while retaining
  explicit base overrides and support for stacked branches.
- Show concise command, file, and search details for Claude and Codex activity.
- Add a command to inspect the detected parent without starting an AI review, and
  extend the regression suite to 163 tests.

CppPilot 1.7.5 supports Visual Studio 2022 and later. A separate package remains
available for Visual Studio 2019.
