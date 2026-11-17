#include <algorithm>
#include <map>
#include <string>
#include <vector>
#include "catalog.h"

int CountSearch()
{
    std::map<std::string, std::vector<int>> items{ { "search", { 3, 1, 2 } } };
    auto& values = items["search"];
    std::sort(values.begin(), values.end());
    return static_cast<int>(values.size());
}
