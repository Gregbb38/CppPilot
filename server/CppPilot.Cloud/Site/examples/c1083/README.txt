CppPilot C1083 reproducible example
https://cpppilot.com/errors/c1083#reproduce

Verified on 2026-12-04 with MSVC 19.51.36260, x64, Windows.

Extract the ZIP and open an x64 Native Tools Command Prompt for Visual Studio
in the extracted directory. The Desktop development with C++ workload
provides the compiler and standard library.

  build.cmd broken

Expected: nonzero exit code and fatal error C1083 for message.hpp. The header
is present in include/, which is outside the compiler's initial search path.

  build.cmd fixed
  build\fixed\example.exe

The fixed command passes /Iinclude to MSVC. It builds the same main.cpp and
the program prints C1083 fixed and exits with code 0. In a Visual Studio
MSBuild project, add the folder under C/C++ > General > Additional Include
Directories for the active configuration and platform.

Both builds use C++17 and write outputs under build.

You may copy, modify and redistribute these example files.
Provided as is, without warranty.
