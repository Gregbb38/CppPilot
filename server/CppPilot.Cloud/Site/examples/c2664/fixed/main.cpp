#include <iostream>

void print(const wchar_t* text) {
    std::wcout << text << L'\n';
}

int main() {
    print(L"Hello");
    return 0;
}
