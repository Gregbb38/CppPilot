// Intentional C2065. Minimal fix: replace cout with count.
// Required behavior: ScaleCount(3) returns 21.
int ScaleCount(int count)
{
    return cout * 7;
}
