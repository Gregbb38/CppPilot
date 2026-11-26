#include <iostream>

struct Counter {
    static int count;
};

int Counter::count = 3;

// The global pointer stores the address in data, outside a function.
int* counter = &Counter::count;

int main() {
    std::cout << *counter << '\n';
    return 0;
}
