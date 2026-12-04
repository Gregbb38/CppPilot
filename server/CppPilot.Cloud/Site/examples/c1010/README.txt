CppPilot C1010 reproducible example
https://cpppilot.com/errors/c1010#reproduce

Verified on 2026-12-04 with MSVC 19.51.36260, x64, Windows.

Extract the ZIP and open an x64 Native Tools Command Prompt for Visual Studio
in the extracted directory. The Desktop development with C++ workload
provides the compiler and standard library.

  build.cmd broken

The script creates example.pch from pch.cpp with /Ycpch.h. It then compiles
broken/main.cpp with /Yupch.h. Expect fatal error C1010 and a nonzero exit
code because this file never includes pch.h.

  build.cmd fixed
  build\fixed\example.exe

The fixed source includes pch.h first. The same /Yu build now succeeds,
and the executable prints C1010 fixed and exits with code 0.
Both builds write outputs under build.

You may copy, modify and redistribute these example files.
Provided as is, without warranty.
