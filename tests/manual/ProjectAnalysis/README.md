# ProjectAnalysis fixture

A solution with deliberate project defects, used by the Project & Solution analysis tests and
Visual Studio scenarios. It is not meant to build: Release links Core, built with the static CRT,
into App, built with the DLL CRT.

- App: AdditionalIncludeDirectories without inheritance and with an absolute path in Debug,
  _DEBUG defined in Release, C++17 in Debug but C++20 in Release, four files without /MP,
  reference to Legacy, which is not in the solution.
- Core: multi-byte character set while the other projects use Unicode, static CRT in Release.
- Tools: the Release solution configuration builds its Debug configuration and does not build
  it, /GL and no incremental link in Debug, special.cpp with its own runtime library,
  conformance mode off, same intermediate directory as Core.
