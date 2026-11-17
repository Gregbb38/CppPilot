# Explainer video demos

Three small solutions, each with one intentional build error, filmed by
`scripts/Record-ExplainerVideos.ps1`. The recorder always works on a fresh
copy: never fix the errors here.

| Folder | Solution | Error | Cause |
| --- | --- | --- | --- |
| `Lnk2019` | `Calculator.sln` | LNK2019 | `compute.cpp` exists on disk but is not in the project |
| `C1083` | `ConfigReader.sln` | C1083 | `thirdparty\include` is not an include directory |
| `Lnk2038` | `RuntimeDemo.sln` (Release x64) | LNK2038 | `App` uses `/MD`, `MathLib` uses `/MT` |
