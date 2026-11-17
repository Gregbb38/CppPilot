#include <iostream>

int main()
{
    const int total = 17;
    int average = total / 2.0;
    std::cout << "average = " << average << std::endl;
    return average > 8 ? 0 : 1;
}
