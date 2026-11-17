#include <cstdio>

int main()
{
    char* title = "Report";
    std::printf("%s\n", title);
    return title[0] == 'R' ? 0 : 1;
}
