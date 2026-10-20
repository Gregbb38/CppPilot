// Intentional C2065. Minimal fix: replace cout with count.
// Required behavior: ScaleCount(3) returns 21, and the program exits with code 0.
int AddCleanValues(int left, int right);

int ScaleCount(int count)
{
    return cout * 7;
}

int main()
{
    return ScaleCount(3) == 21 && AddCleanValues(2, 5) == 7 ? 0 : 1;
}
