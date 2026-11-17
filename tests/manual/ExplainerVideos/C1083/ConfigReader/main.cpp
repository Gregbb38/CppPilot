#include <cstdio>
#include <json.hpp>

int main()
{
    const int port = json::ReadInt("{ \"port\": 8080 }", "port");
    std::printf("port = %d\n", port);
    return port == 8080 ? 0 : 1;
}
