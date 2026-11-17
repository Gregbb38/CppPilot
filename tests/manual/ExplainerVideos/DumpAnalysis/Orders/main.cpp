#include <cstdio>
#include "crashhandler.h"

struct Order
{
    int id;
    int quantity;
};

struct Customer
{
    const char* name;
    const Order* lastOrder;
};

int ItemsToShip(const Customer& customer)
{
    return customer.lastOrder->quantity;
}

int wmain(int argc, wchar_t** argv)
{
    InstallCrashHandler(argc > 1 ? argv[1] : L"orders.dmp");
    const Order order{ 101, 2 };
    const Customer customers[] = { { "Ada", &order }, { "Grace", nullptr } };
    int total = 0;
    for (const Customer& customer : customers)
    {
        total += ItemsToShip(customer);
    }
    std::printf("items to ship: %d\n", total);
    return 0;
}
