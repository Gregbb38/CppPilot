#include <iostream>
#include <vector>

int main()
{
    const std::vector<int> scores{ 12, 7, 31 };
    int count = scores.size();
    std::cout << "count = " << count << std::endl;
    return count == 3 ? 0 : 1;
}
