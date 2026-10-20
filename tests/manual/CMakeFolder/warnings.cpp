// Intentional C4100 and C4244 at warning level /W4.
// The conversion deliberately rounds toward zero; preserve that behavior.
int TruncateCount(double preciseCount, int unusedFlag)
{
    int count = preciseCount;
    return count;
}

int main()
{
    return TruncateCount(2.9, 0) == 2 ? 0 : 1;
}
