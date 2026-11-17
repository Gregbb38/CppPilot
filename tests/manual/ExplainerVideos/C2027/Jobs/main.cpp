#include "job.h"
#include "printer.h"

int main()
{
    Printer printer;
    Job("report.txt").Run(printer);
    return 0;
}
