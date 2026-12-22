@echo off
rem Builds sas_engine.dll with the C++ compiler of Visual Studio (any edition with the C++ workload). %1 = output folder
setlocal
cd /d "%~dp0"
for /f "usebackq delims=" %%i in (`"%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath 2^>nul`) do set VS=%%i
if "%VS%"=="" (echo Visual Studio with the C++ workload is needed & exit /b 1)
call "%VS%\VC\Auxiliary\Build\vcvars64.bat" >nul 2>nul || exit /b 1
set OUT=%~1
if "%OUT%"=="" set OUT=obj
if not exist obj mkdir obj
if not exist "%OUT%" mkdir "%OUT%"
cl /nologo /std:c++17 /O2 /MT /EHsc /LD /utf-8 /W3 /DUNICODE /D_UNICODE /DWINVER=0x0A00 /D_WIN32_WINNT=0x0A00 /MP3 /Foobj\ gpu.cpp media.cpp compose.cpp /Fe"%OUT%\sas_engine.dll" /link /NOIMPLIB /NOEXP d3d11.lib dxgi.lib d3dcompiler.lib mfplat.lib mfreadwrite.lib mfuuid.lib mf.lib d2d1.lib dwrite.lib dxguid.lib windowscodecs.lib ole32.lib oleaut32.lib propsys.lib avrt.lib user32.lib
