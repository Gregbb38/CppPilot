#include <cstdio>
#include <vector>

double Average(const std::vector<double>& values)
{
    double sum = 0;
    for (double value : values)
    {
        sum += value;
    }
    return values.empty() ? 0 : sum / values.size();
}

int main()
{
    const std::vector<double> amounts{ 12.5, 40.0, 7.25 };
    std::printf("average = %.2f\n", Average(amounts));
    return 0;
}
