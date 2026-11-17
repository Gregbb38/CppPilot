#pragma once
#include <cstdlib>
#include <cstring>

// A tiny stand-in for a third-party JSON header.
namespace json
{
    inline int ReadInt(const char* text, const char* key)
    {
        const char* found = std::strstr(text, key);
        if (found == nullptr)
            return 0;
        found = std::strchr(found, ':');
        return found != nullptr ? std::atoi(found + 1) : 0;
    }
}
