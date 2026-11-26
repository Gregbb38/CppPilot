#include <iostream>

int main() {
    int value = 3;
    void* raw = &value;
    int* pointer = raw;
    std::cout << *pointer << '\n';
    return 0;
}
