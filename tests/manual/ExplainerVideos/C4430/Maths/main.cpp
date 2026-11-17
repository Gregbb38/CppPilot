#include <cstdio>

Square(int value)
{
    return value * value;
}

int main()
{
    std::printf("%d\n", Square(5));
    return Square(5) == 25 ? 0 : 1;
}
