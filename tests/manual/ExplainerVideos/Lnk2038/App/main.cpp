#include <cstdio>
#include "mathlib.h"

int main()
{
    const std::string text = Describe(3);
    std::printf("%s\n", text.c_str());
    return text == "value = 6" ? 0 : 1;
}
