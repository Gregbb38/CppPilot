#include <algorithm>
#include <map>
#include <string>
#include <vector>
#include "catalog.h"

int CountBooks()
{
    std::map<std::string, std::vector<int>> items{ { "books", { 3, 1, 2 } } };
    auto& values = items["books"];
    std::sort(values.begin(), values.end());
    return static_cast<int>(values.size());
}
