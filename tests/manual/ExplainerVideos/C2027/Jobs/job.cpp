#include "job.h"

void Job::Run(Printer& printer) const
{
    printer.Print(text_);
}
