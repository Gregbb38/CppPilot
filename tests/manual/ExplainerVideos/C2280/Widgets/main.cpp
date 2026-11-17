#include <cstdio>
#include <memory>

struct Widget
{
    int id = 7;
};

int main()
{
    std::unique_ptr<Widget> widget = std::make_unique<Widget>();
    std::unique_ptr<Widget> owner = widget;
    std::printf("widget %d\n", owner->id);
    return owner->id == 7 ? 0 : 1;
}
