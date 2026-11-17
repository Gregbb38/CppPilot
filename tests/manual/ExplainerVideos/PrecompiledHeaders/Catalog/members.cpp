#include <algorithm>
#include <map>
#include <string>
#include <vector>
#include "catalog.h"

int CountMembers()
{
    std::map<std::string, std::vector<int>> items{ { "members", { 3, 1, 2 } } };
    auto& values = items["members"];
    std::sort(values.begin(), values.end());
    return static_cast<int>(values.size());
}
