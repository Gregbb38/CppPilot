#include <algorithm>
#include <map>
#include <string>
#include <vector>
#include "catalog.h"

int CountAuthors()
{
    std::map<std::string, std::vector<int>> items{ { "authors", { 3, 1, 2 } } };
    auto& values = items["authors"];
    std::sort(values.begin(), values.end());
    return static_cast<int>(values.size());
}
