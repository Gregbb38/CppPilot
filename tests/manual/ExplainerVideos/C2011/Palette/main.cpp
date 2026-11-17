#include <cstdio>
#include "color.h"
#include "palette.h"

int main()
{
    Palette palette{ { 255, 255, 255 }, { 0, 0, 0 } };
    Color accent{ 0, 120, 215 };
    std::printf("accent blue = %d\n", accent.blue);
    return palette.background.red == 255 ? 0 : 1;
}
