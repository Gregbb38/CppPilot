#include <cstring>
#include <vector>

struct Customer
{
    const char* name;
    int points;
};

Customer* FindCustomer(std::vector<Customer>& customers, const char* name)
{
    for (auto& customer : customers)
    {
        if (std::strcmp(customer.name, name) == 0)
        {
            return &customer;
        }
    }
    return nullptr;
}

void AddPoints(std::vector<Customer>& customers, const char* name, int points)
{
    Customer* customer = FindCustomer(customers, name);
    customer->points += points;
}

int main()
{
    std::vector<Customer> customers{ { "Ada", 120 }, { "Linus", 80 } };
    AddPoints(customers, "Ada", 10);
    AddPoints(customers, "Grace", 25);
    return customers[0].points == 130 ? 0 : 1;
}
