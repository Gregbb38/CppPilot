#include <cstdio>
#include <cart.h>

int main()
{
    const double prices[] = { 9.99, 24.50, 3.25 };
    std::printf("total = %.2f\n", engine::Total(prices, 3));
    return 0;
}
