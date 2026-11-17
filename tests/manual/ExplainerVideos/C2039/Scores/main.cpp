#include <cstdio>
#include <vector>

int main()
{
    std::vector<int> scores;
    scores.pushback(42);
    std::printf("first score: %d\n", scores[0]);
    return scores[0] == 42 ? 0 : 1;
}
