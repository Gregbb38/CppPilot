#include <algorithm>
#include <map>
#include <string>
#include <vector>
#include "catalog.h"

int CountShelves()
{
    std::map<std::string, std::vector<int>> items{ { "shelves", { 3, 1, 2 } } };
    auto& values = items["shelves"];
    std::sort(values.begin(), values.end());
    return static_cast<int>(values.size());
}
