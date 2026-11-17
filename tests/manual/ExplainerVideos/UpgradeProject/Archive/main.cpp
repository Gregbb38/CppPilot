#include <cstdio>
#include <map>
#include <string>

int main()
{
    std::map<std::string, int> boxes{ { "invoices", 12 }, { "letters", 40 } };
    for (const auto& box : boxes)
    {
        std::printf("%s: %d\n", box.first.c_str(), box.second);
    }
    return 0;
}
