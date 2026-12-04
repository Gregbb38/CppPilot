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
set "flags=/nologo /std:c++17 /EHsc /W4 /permissive- /Od /c"
set "computeObject="
cl %flags% /Fo"%output%\main.obj" main.cpp
if errorlevel 1 goto done
if /i "%~1"=="broken" goto link
cl %flags% /Fo"%output%\compute.obj" compute.cpp
if errorlevel 1 goto done
set "computeObject=%output%\compute.obj"

:link
link /nologo /out:"%output%\example.exe" "%output%\main.obj" %computeObject%

:done
set "buildExit=%errorlevel%"
popd
exit /b %buildExit%
