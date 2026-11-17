#pragma once
#include <cstdio>

class Printer
{
public:
    void Print(const char* text) { std::printf("%s\n", text); }
};
