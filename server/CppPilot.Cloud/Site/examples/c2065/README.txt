CppPilot C2065 reproducible example
https://cpppilot.com/errors/c2065#reproduce

Verified on 2026-12-04 with MSVC 19.51.36260, x64, Windows.

Extract the ZIP and open an x64 Native Tools Command Prompt for Visual Studio
in the extracted directory. The Desktop development with C++ workload
provides the compiler and standard library.

  build.cmd broken

Expected: nonzero exit code and C2065 for cout. MSVC may also report C2039.
The source includes <string> and uses std::cout. Add <iostream> to make its
declaration visible.

  build.cmd fixed
  build\fixed\example.exe

Expected: the build succeeds and the program prints C2065 fixed and exits
with code 0. Both builds use C++17 and write outputs under build.

You may copy, modify and redistribute these example files.
Provided as is, without warranty.
