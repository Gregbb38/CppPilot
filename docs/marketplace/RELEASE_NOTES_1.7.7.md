# CppPilot 1.7.7

CppPilot 1.7.7 lets you choose a branch review base in Visual Studio when Git
history cannot identify one parent with confidence.

## What's improved

- See plausible parent branches and tags in a review dialog, or enter another
  Git reference.
- Validate the selected base before the review begins and reject a missing ref
  or one that already contains the current branch tip.
- Apply the selection only to this review; repository Git configuration stays
  unchanged.
- Expand Git regression coverage for ambiguous candidate lists and selected
  review patches.

CppPilot 1.7.7 supports Visual Studio 2022 and later. A separate package remains
available for Visual Studio 2019.
