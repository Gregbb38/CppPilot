#pragma once

// Writes a minidump next to the program when it crashes, as a shipped program does.
void InstallCrashHandler(const wchar_t* dumpPath);
