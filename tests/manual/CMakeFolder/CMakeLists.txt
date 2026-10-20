# CppPilot test project for Visual Studio's "Open Folder" CMake mode.
# Open this folder in Visual Studio (File > Open > Folder), not a .sln.
cmake_minimum_required(VERSION 3.20)
project(CppPilotCMake LANGUAGES CXX)

set(CMAKE_CXX_STANDARD 17)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
add_compile_options(/W4)

# Expected: builds without errors or warnings.
add_library(cmake_clean STATIC clean.cpp)

# Expected: C2065 for "cout" (minimal fix: count).
add_executable(cmake_broken broken.cpp)
target_link_libraries(cmake_broken PRIVATE cmake_clean)

# Expected: C4100 and C4244, and a successful build.
add_executable(cmake_warning warnings.cpp)
