CppPilot LNK2001 reproducible example
https://cpppilot.com/errors/lnk2001

Verified on 2026-11-26 with MSVC 19.51.36260, x64, Windows.
Both the expected diagnostic and corrected program output were checked.

Requirements
Windows and Visual Studio with the Desktop development with C++ workload.
Use an x64 Native Tools Command Prompt for Visual Studio.
No third-party packages, network access, IDE solution or CMake are needed.

Extract all files, then change to this directory and run:

  build.cmd broken

Expected: nonzero exit code and LNK2001 in the compiler/linker output.
LNK1120 may follow LNK2001 as a summary. Do not run a broken executable.

  build.cmd fixed
  build\fixed\example.exe

Expected: successful compilation, executable prints 3, exit code 0.
Other diagnostics or wording may depend on the MSVC version.
The script uses /std:c++17 /EHsc /W4 /permissive- /Od for both versions.
To identify your compiler, run cl /Bv in the same prompt.
Build outputs stay in the build directory; source files are not changed.

Compare broken/main.cpp with fixed/main.cpp to see the correction.
The article explains the cause and when the correction is appropriate.

You may copy, modify and redistribute these example files.
Provided as is, without warranty.
