#pragma once

class Printer;

class Job
{
public:
    explicit Job(const char* text) : text_(text) {}
    void Run(Printer& printer) const;

private:
    const char* text_;
};
