#include <cstdio>
#include <cstring>
#include <intrin.h>
#include <stdexcept>
#include <string>

struct Item
{
    int id;
    int weight;
};

static int CalculateTotal(const Item* items, int count, int multiplier, bool raiseException)
{
    int total = 0;
    for (int index = 0; index < count; ++index)
    {
        total += items[index].weight * multiplier;
    }

    const char* marker = "CPPPILOT_DEBUG_FIXTURE";
    const std::string longNote(600, 'x');
    // At the break: count=3, multiplier=2, total=20; items have IDs 101,202,303.
    // longNote exercises value truncation when Natvis exposes the string.
    if (raiseException)
    {
        throw std::runtime_error(marker); // Intentional unhandled C++ exception.
    }
    __debugbreak(); // Start with F5 inside Visual Studio, not Ctrl+F5.
    std::printf("%s: total=%d, noteLength=%zu\n", marker, total, longNote.size());
    return total;
}

static int RunBasket(bool raiseException)
{
    const Item items[] = { {101, 2}, {202, 3}, {303, 5} };
    return CalculateTotal(items, 3, 2, raiseException);
}

int main(int argc, char** argv)
{
    const bool raiseException = argc > 1 && std::strcmp(argv[1], "--exception") == 0;
    return RunBasket(raiseException) == 20 ? 0 : 1;
}
