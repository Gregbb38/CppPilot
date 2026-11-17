#include <cstdio>
#include <fstream>

int main()
{
    std::ifstream settings("app settings.json");
    std::printf("settings %s\n", settings ? "found" : "missing");
    return 0;
}
