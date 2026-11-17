#include <cstdio>
#include <string>
#include <vector>
#include "catalog.h"

int main()
{
    const int total = CountBooks() + CountAuthors() + CountShelves() + CountLoans() + CountMembers()
        + CountSearch() + CountReports() + CountPrices() + CountStock() + CountLabels();
    std::printf("%d entries\n", total);
    return 0;
}
