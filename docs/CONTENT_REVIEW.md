# C++ documentation review — 13 November 2026

## Scope

Reviewed the existing diagnostic and how-to content for technical overstatements and project-system ambiguity. Added a documentation portal and deterministic search over existing guides, examples, and explicitly labeled official references. No AI service or provider account is required to use documentation search.

## Corrections

| Page | Correction |
| --- | --- |
| LNK2001 | Can report unresolved functions as well as variables and static members. Its distinction from LNK2019 is not that references only come from data. |
| LNK2005 | Qualified the one-definition explanation to account for inline entities and templates. |
| LNK1120 | References to preceding diagnostics no longer assume the unresolved symbol is always a function with no definition anywhere. |
| C2039 | Distinguished a member absent from a static type from incorrect pointer-access syntax, which can produce a different diagnostic. |
| C2440 | Clarified pointer-to-const versus const-pointer terminology. |
| C2280 | Distinguished non-copyable and movable types, noted std::mutex is not movable, and qualified implicit moves for classes with a unique_ptr member and a user-declared destructor. |
| C2027 | Qualified what a forward declaration permits and when a complete type is required. |
| C1004 | Added an unclosed conditional-compilation example and noted the exact diagnostic can vary with context. |
| MSB3073 | A failing Exec task can stop a pre-build event before compilation; failure can also come from output matching despite a zero exit code. |
| Build performance | /MP may already be enabled; distinguished compiler-invocation parallelism from MSBuild project parallelism. |
| Precompiled headers | Reuse requires compatible settings and build configurations; avoided implying one PCH works for every configuration. |
| Project migration | Added linker/Redistributable restrictions and exact-toolset requirements for /GL and /LTCG, including minor versions. |
| Project analysis feature | Stated that the evaluated .vcxproj analysis targets MSBuild projects rather than a folder-based CMake configuration model. |

Each diagnostic and how-to page now has official source links and a scope panel. Fifty distinct Microsoft reference URLs were checked; three compiler-reference paths were corrected and rechecked. A successful link check establishes availability, not blanket validation of every claim or example.

Key sources: [LNK2001](https://learn.microsoft.com/en-us/cpp/error-messages/tool-errors/linker-tools-error-lnk2001), [MSB3073](https://learn.microsoft.com/en-us/visualstudio/msbuild/errors/msb3073), [C2280](https://learn.microsoft.com/en-us/cpp/error-messages/compiler-errors-1/compiler-error-c2280), [MSVC binary compatibility](https://learn.microsoft.com/en-us/cpp/porting/binary-compat-2015-2017), [precompiled headers](https://learn.microsoft.com/en-us/cpp/build/creating-precompiled-header-files).

## Search behavior

- `/docs` groups existing material under compilation, configuration, dependencies, CMake, debugging, and performance.
- `/search` accepts a code, pasted diagnostic, or symptom, with content, project-system, and topic filters.
- Exact diagnostic matches outrank examples. Selected English and French symptom aliases cover common searches; this is text retrieval, not semantic or generated answering.
- Example results link to the corresponding cause or section. Official references are identified as external.
- Results are paginated, encoded, and limited to the existing catalog. Unsupported queries show an empty state.
- Search-result URLs are noindex and excluded from the sitemap. `/docs` is canonical and included in the sitemap.

## Verification and limits

The Cloud project tests check ranking, diagnostic-message matching, filters, anchors, empty states, HTML encoding, Unicode truncation, pagination, canonical URLs, and site metadata. No full solution or FullSoftwareSuite build is required.

Examples remain focused excerpts. This review does not claim a build-tested matrix across every Visual Studio/toolset version. Complete downloadable reproductions and additional CMake, dependency, and debugging tutorials remain a subsequent content phase.
