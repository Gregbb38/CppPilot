#include <cstdio>
#include "counter.h"

int main()
{
    Counter::Increment();
    Counter::Increment();
    std::printf("count = %d\n", Counter::count);
    return Counter::count == 2 ? 0 : 1;
}
