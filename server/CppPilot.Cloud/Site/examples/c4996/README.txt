CppPilot C4996 reproducible example
https://cpppilot.com/errors/c4996#reproduce

Verified on 2026-12-16 with MSVC 19.52.37029, x64, Windows.

Extract the ZIP and open an x64 Native Tools Command Prompt for Visual Studio
in the extracted directory. The Desktop development with C++ workload
provides the compiler and standard library.

  build.cmd broken

Expected: nonzero exit code and C4996 for strcpy. The build script turns on
SDL checks (/sdl), as new Visual Studio projects do, so the warning is
reported as an error. Calling strcpy_s, which knows the size of the array,
removes it.

  build.cmd fixed
  build\fixed\example.exe

Expected: the build succeeds and the program prints C4996 fixed and exits
with code 0. Both builds use C++17 and write outputs under build.

You may copy, modify and redistribute these example files.
Provided as is, without warranty.
