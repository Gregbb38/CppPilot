#include <cstdio>
#include "util.h"

int Perimeter(int width, int height);

int main()
{
    std::printf("Twice(3) = %d, Perimeter(2, 3) = %d\n", Twice(3), Perimeter(2, 3));
    return Perimeter(2, 3) == 10 ? 0 : 1;
}
