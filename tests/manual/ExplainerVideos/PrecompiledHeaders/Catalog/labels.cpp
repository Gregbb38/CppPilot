#include <algorithm>
#include <map>
#include <string>
#include <vector>
#include "catalog.h"

int CountLabels()
{
    std::map<std::string, std::vector<int>> items{ { "labels", { 3, 1, 2 } } };
    auto& values = items["labels"];
    std::sort(values.begin(), values.end());
    return static_cast<int>(values.size());
}
