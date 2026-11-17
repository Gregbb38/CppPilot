#include <cstdio>
#include <string>

void Greet(std::string& name)
{
    std::printf("Hello, %s!\n", name.c_str());
}

int main()
{
    Greet("World");
    return 0;
}
