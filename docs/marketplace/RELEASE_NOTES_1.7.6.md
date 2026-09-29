# CppPilot 1.7.6

CppPilot 1.7.6 makes branch reviews more reliable when a Git history has tags,
merges, renamed branches, or incomplete remote metadata.

## What's improved

- Identify the repository's default branch by its commit even if the local
  branch has been renamed, and keep unrelated branches with the same name
  eligible for review.
- Recover a tagged review base when a remote has only one branch but no default
  `HEAD` marker, or when the reviewed branch has already been merged.
- Stop the review and show the competing refs when the Git graph cannot prove
  whether the parent is a tag or a branch at a later merge.
- Allow a repository-specific `cpppilot.baseBranch` setting to resolve such an
  ambiguity explicitly.
- Expand automated coverage to 164 regression tests.

CppPilot 1.7.6 supports Visual Studio 2022 and later. A separate package remains
available for Visual Studio 2019.
