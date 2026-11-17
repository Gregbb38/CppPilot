#include "cart.h"

double engine::Total(const double* prices, int count)
{
    double total = 0;
    for (int i = 0; i < count; ++i)
    {
        total += prices[i];
    }
    return total;
}
