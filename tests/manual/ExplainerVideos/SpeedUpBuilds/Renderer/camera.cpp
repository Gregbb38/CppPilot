#include "render.h"
#include <cmath>

double CameraDistance(double x, double y, double z)
{
    return std::sqrt(x * x + y * y + z * z);
}
