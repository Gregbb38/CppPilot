#include <cstdio>

int main()
{
    const int values[] = { 4, 8, 15 };
    std::printf("Average: %d\n", Average(values, 3));
    return Average(values, 3) == 9 ? 0 : 1;
}

int Average(const int* values, int count)
{
    int sum = 0;
    for (int i = 0; i < count; ++i)
        sum += values[i];
    return sum / count;
}
