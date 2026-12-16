#include <cstdio>
#include <cstring>

int main()
{
    char message[16];
    strcpy_s(message, "C4996 fixed");
    std::printf("%s\n", message);
}
