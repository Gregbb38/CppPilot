#include <cstdio>

int main()
{
    const double readings[] = { 21.5, 22.0, 21.8 };
    double sum = 0;
    for (double reading : readings)
    {
        sum += reading;
    }
    std::printf("average temperature = %.1f\n", sum / 3);
    return 0;
}
