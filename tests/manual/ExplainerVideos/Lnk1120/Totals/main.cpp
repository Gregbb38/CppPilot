#include <cstdio>
#include "calc.h"

int main()
{
    std::printf("total = %d\n", Add(40, 2));
    std::printf("change = %d\n", Subtract(50, 8));
    return Add(40, 2) == Subtract(50, 8) ? 0 : 1;
}
