#include <cstdio>

class Counter
{
public:
    int Next() { return ++value_; }

private:
    int value_ = 0;
};

int Counter::Next()
{
    return ++value_;
}

int main()
{
    Counter counter;
    counter.Next();
    std::printf("count = %d\n", counter.Next());
    return 0;
}
