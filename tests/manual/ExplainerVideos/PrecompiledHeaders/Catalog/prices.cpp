#include <algorithm>
#include <map>
#include <string>
#include <vector>
#include "catalog.h"

int CountPrices()
{
    std::map<std::string, std::vector<int>> items{ { "prices", { 3, 1, 2 } } };
    auto& values = items["prices"];
    std::sort(values.begin(), values.end());
    return static_cast<int>(values.size());
}
