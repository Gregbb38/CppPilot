#include <cstdio>
#include "render.h"

int main()
{
    const double distance = CameraDistance(3, 4, 0);
    std::printf("%d objects, mesh %.1f, light %.2f\n", SceneObjects(), MeshArea(2, 3), LightIntensity(100, distance));
    return 0;
}
