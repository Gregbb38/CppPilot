#include <cstdio>
#include <string>

class Logger
{
public:
    void Write(string message) { std::printf("[log] %s\n", message.c_str()); }
};

int main()
{
    Logger logger;
    logger.Write("started");
    return 0;
}
