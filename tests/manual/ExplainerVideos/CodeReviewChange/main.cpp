#include <cstdio>
#include <vector>

double Average(const std::vector<double>& values)
{
    double sum = 0;
    for (size_t i = 0; i <= values.size(); ++i)
    {
        sum += values[i];
    }
    return sum / values.size();
}

int main()
{
    const std::vector<double> amounts{ 12.5, 40.0, 7.25 };
    std::printf("average = %.2f\n", Average(amounts));
    return 0;
}
