#include <string>
#include <vector>

int main()
{
    std::vector<std::string> titles;
    titles.pushback("Dune");
    titles.pushback("Solaris");
    std::cout << "Books: " << Count(titles) << "\n";
    return 0;
}

int Count(const std::vector<std::string>& items)
{
    return static_cast<int>(items.size());
}
