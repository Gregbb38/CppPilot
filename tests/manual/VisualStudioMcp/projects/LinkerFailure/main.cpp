// Intentional LNK2019 and LNK1120: declaration with no definition.
// Minimal fix: define DoubleValue(int value) to return value * 2.
int DoubleValue(int value);

int main()
{
    return DoubleValue(3) == 6 ? 0 : 1;
}
