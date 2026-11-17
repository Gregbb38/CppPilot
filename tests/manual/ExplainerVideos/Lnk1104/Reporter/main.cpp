#include <cstdio>
#include <mylib.h>

int main()
{
    std::printf("Report generated with mylib %s\n", mylib::Version());
    return 0;
}
