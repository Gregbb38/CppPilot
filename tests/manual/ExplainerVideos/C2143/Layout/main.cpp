#include <cstdio>

class Window
{
public:
    Widget* content = nullptr;
};

class Widget
{
public:
    int id = 7;
};

int main()
{
    Window window;
    std::printf("content: %s\n", window.content ? "set" : "empty");
    return window.content == nullptr ? 0 : 1;
}
