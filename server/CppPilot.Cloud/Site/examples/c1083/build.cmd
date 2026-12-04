@echo off
setlocal
set "exampleInclude="
if /i "%~1"=="broken" goto build
if /i "%~1"=="fixed" (
    set "exampleInclude=/Iinclude"
    goto build
)
echo Usage: build.cmd broken ^| fixed
exit /b 2

:build
where cl.exe >nul 2>nul
if errorlevel 1 (
    echo Open an x64 Native Tools Command Prompt for Visual Studio first.
    exit /b 2
)
pushd "%~dp0"
if errorlevel 1 exit /b 2
if not exist "build\%~1" mkdir "build\%~1"
if not exist "build\%~1" (
    popd
    exit /b 2
)
cl /nologo /std:c++17 /EHsc /W4 /permissive- /Od %exampleInclude% /Fo"build\%~1\main.obj" /Fe"build\%~1\example.exe" main.cpp
set "buildExit=%errorlevel%"
popd
exit /b %buildExit%
