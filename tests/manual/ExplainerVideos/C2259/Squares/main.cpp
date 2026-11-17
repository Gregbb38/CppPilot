#include <cstdio>

class Shape
{
public:
    virtual ~Shape() = default;
    virtual double Area() const = 0;
};

class Square : public Shape
{
public:
    explicit Square(double side) : side_(side) {}
    double Area() { return side_ * side_; }

private:
    double side_;
};

int main()
{
    Square square(3.0);
    const Shape& shape = square;
    std::printf("area = %.1f\n", shape.Area());
    return shape.Area() == 9.0 ? 0 : 1;
}
