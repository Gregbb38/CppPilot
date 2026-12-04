CppPilot LNK2019 reproducible example
https://cpppilot.com/errors/lnk2019#reproduce

Verified on 2026-12-04 with MSVC 19.51.36260, x64, Windows.

Extract the ZIP and open an x64 Native Tools Command Prompt for Visual Studio
in the extracted directory. The Desktop development with C++ workload
provides the compiler and linker.

  build.cmd broken

main.cpp compiles. The linker receives only main.obj and reports LNK2019
for Compute, referenced from main, followed by LNK1120. The source file
compute.cpp is present on disk but is absent from the build.

  build.cmd fixed
  build\fixed\example.exe

The fixed build compiles compute.cpp and links compute.obj with main.obj.
It prints Compute(21) = 42 and exits with code 0. Both builds write outputs
under build.

In an MSBuild project, include compute.cpp as a C/C++ Compiler item and
check that Excluded From Build is No for the active configuration.

You may copy, modify and redistribute these example files.
Provided as is, without warranty.
