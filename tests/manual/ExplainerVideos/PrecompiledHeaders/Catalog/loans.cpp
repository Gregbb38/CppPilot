#include <algorithm>
#include <map>
#include <string>
#include <vector>
#include "catalog.h"

int CountLoans()
{
    std::map<std::string, std::vector<int>> items{ { "loans", { 3, 1, 2 } } };
    auto& values = items["loans"];
    std::sort(values.begin(), values.end());
    return static_cast<int>(values.size());
}
