#include <cstdio>

class Point
{
public:
    Point(int x, int y) : x_(x), y_(y) {}
    int X() const { return x_; }
    int Y() const { return y_; }

private:
    int x_;
    int y_;
};

int main()
{
    Point origin;
    std::printf("origin = (%d, %d)\n", origin.X(), origin.Y());
    return origin.X() == 0 && origin.Y() == 0 ? 0 : 1;
}
