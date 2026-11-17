#include "render.h"

double LightIntensity(double power, double distance)
{
    return distance > 0 ? power / (distance * distance) : power;
}
