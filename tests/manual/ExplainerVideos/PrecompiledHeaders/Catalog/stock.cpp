#include <algorithm>
#include <map>
#include <string>
#include <vector>
#include "catalog.h"

int CountStock()
{
    std::map<std::string, std::vector<int>> items{ { "stock", { 3, 1, 2 } } };
    auto& values = items["stock"];
    std::sort(values.begin(), values.end());
    return static_cast<int>(values.size());
}
