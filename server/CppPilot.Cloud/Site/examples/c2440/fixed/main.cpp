#include <iostream>

int main() {
    int value = 3;
    void* raw = &value;
    int* pointer = static_cast<int*>(raw);
    std::cout << *pointer << '\n';
    return 0;
}
