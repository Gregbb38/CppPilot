#include <algorithm>
#include <map>
#include <string>
#include <vector>
#include "catalog.h"

int CountReports()
{
    std::map<std::string, std::vector<int>> items{ { "reports", { 3, 1, 2 } } };
    auto& values = items["reports"];
    std::sort(values.begin(), values.end());
    return static_cast<int>(values.size());
}
