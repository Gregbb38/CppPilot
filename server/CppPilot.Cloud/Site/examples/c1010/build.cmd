@echo off
setlocal
if /i "%~1"=="broken" goto build
if /i "%~1"=="fixed" goto build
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
set "output=build\%~1"
if not exist "%output%" mkdir "%output%"
if not exist "%output%" (
    popd
    exit /b 2
)
set "flags=/nologo /std:c++17 /EHsc /W4 /permissive- /Od"
cl %flags% /c /Ycpch.h /Fp"%output%\example.pch" /Fo"%output%\pch.obj" pch.cpp
if errorlevel 1 goto done
cl %flags% /I. /Yupch.h /Fp"%output%\example.pch" /Fo"%output%\main.obj" /Fe"%output%\example.exe" "%~1\main.cpp" "%output%\pch.obj"

:done
set "buildExit=%errorlevel%"
popd
exit /b %buildExit%
