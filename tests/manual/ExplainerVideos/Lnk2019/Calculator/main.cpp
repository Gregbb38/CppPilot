#include <cstdio>
#include "compute.h"

int main()
{
    std::printf("Compute(3) = %d\n", Compute(3));
    return Compute(3) == 6 ? 0 : 1;
}
