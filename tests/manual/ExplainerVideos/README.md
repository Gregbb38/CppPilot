# Explainer video demos

Three small solutions, each with one intentional build error, filmed by
`scripts/Record-ExplainerVideos.ps1`. The recorder always works on a fresh
copy: never fix the errors here.

| Folder | Solution | Error | Cause |
| --- | --- | --- | --- |
| `Lnk2019` | `Calculator.sln` | LNK2019 | `compute.cpp` exists on disk but is not in the project |
| `C1083` | `ConfigReader.sln` | C1083 | `thirdparty\include` is not an include directory |
| `Lnk2038` | `RuntimeDemo.sln` (Release x64) | LNK2038 | `App` uses `/MD`, `MathLib` uses `/MT` |
| `C2065` | `Greeter.sln` | C2065 | `std::cout` used without `#include <iostream>` |
| `Lnk1104` | `Reporter.sln` | LNK1104 | `thirdparty\lib` is not a library directory (`vendor/mylib` builds `mylib.lib` before the take) |
| `Lnk2005` | `Geometry.sln` | LNK2005 | `Twice` is defined in `util.h`, included by two source files |
| `Lnk2001` | `Counter.sln` | LNK2001 | `Counter::count` is declared `static` but never defined |
| `C1010` | `Inventory.sln` | C1010 | `report.cpp` does not include `pch.h` in a project that uses it |
| `C3861` | `Stats.sln` | C3861 | `Average` is called in `main` but declared only below it |
| `C2039` | `Scores.sln` | C2039 | `push_back` is misspelled `pushback` |
| `C2280` | `Widgets.sln` | C2280 | a `std::unique_ptr` is copied instead of moved |
| `C2512` | `Shapes.sln` | C2512 | `Point origin;` while `Point` only has a constructor with parameters |
| `C2440` | `Labels.sln` | C2440 | the string literal `"Report"` is assigned to a `char*` (conformance mode on) |
| `C2664` | `Mailer.sln` | C2664 | `Greet("World")` while `Greet` takes a `std::string&` (conformance mode on) |
| `C2259` | `Squares.sln` | C2259 | `Square::Area()` misses the `const` of the pure virtual `Shape::Area() const` |
| `C2143` | `Layout.sln` | C2143 | `Window` has a `Widget*` member while `Widget` is defined only below it |
| `C2011` | `Palette.sln` | C2011 | `color.h` has no include guard and is included by `main.cpp` and `palette.h` |
| `C2027` | `Jobs.sln` | C2027 | `job.cpp` calls `Printer::Print` but only `job.h` forward-declares `Printer` |
| `C2061` | `Logger.sln` | C2061 | `Logger::Write(string message)` without the `std::` prefix |
| `C2084` | `Tally.sln` | C2084 | `Counter::Next` has a body in the class and another one below it |
| `C4996` | `Copier.sln` | C4996 | `std::strcpy` in a project with SDL checks (`/sdl`), which makes C4996 an error |
| `C2001` | `Paths.sln` | C2001 | `"C:\Data\"`: the last backslash escapes the closing quote |
| `C4430` | `Maths.sln` | C4430 | `Square(int value)` has no return type |
| `C4244` | `Grades.sln` | C4244 (with C2220) | `int average = total / 2.0;` in a project that treats warnings as errors |
| `Lnk1120` | `Totals.sln` | LNK2019, then LNK1120 | `calc.cpp` defines `Substract` instead of `Subtract` |
| `Lnk1112` | `Sensors.sln` | LNK1112 | **Linker > Advanced > Target Machine** is `MachineX86` in an x64 project |
| `C4267` | `Roster.sln` | C4267 (with C2220) | `int count = scores.size();` in a project that treats warnings as errors |
| `Msb3073` | `Launcher.sln` | MSB3073 | the post-build event copies `app settings.json` without quotes around the paths |
| `Msb8020` | `Legacy.sln` | MSB8020 | **General > Platform Toolset** is `v120` (Visual Studio 2013), which is not installed |
| `FixBuildErrors` | `Library.sln` | C2039, C2065, C3861 | five errors for the feature video: `pushback` twice, `std::cout` without `<iostream>`, `Count` used before its declaration |
| `ProjectAnalysis` | `Storefront.sln` | (none: settings) | feature video: Engine uses `/MT` and Storefront `/MD` in Release, Storefront defines `_DEBUG` in Release, Release include directories drop inherited values |
| `CodeReview` | `Ledger.sln` | (none: review) | feature video: the take writes `CodeReviewChange/main.cpp` over the committed file (loop with `<=` and no empty-vector guard) |
| `CrashAnalysis` | `Loyalty.sln` | (none: crash) | feature video: `AddPoints` dereferences the `nullptr` that `FindCustomer` returns for an unknown name; Windows subsystem, so no console window |
| `DumpAnalysis` | `Orders.sln` | (none: dump) | guide video: the take builds Orders and runs it hidden; its crash handler writes `orders.dmp` (null `lastOrder` for a customer without an order) |
| `SpeedUpBuilds` | `Renderer.sln` | (none: settings) | guide video: five source files without `/MP`, whole program optimization and no incremental linking in Debug |
| `UpgradeProject` | `Archive.sln` | (none: settings) | guide video: C++14, conformance mode off, Minimal Rebuild (`/Gm`) in Debug |
| `PrecompiledHeaders` | `Catalog.sln` | (none: settings) | guide video: eleven source files that include the same standard headers, without a precompiled header |
