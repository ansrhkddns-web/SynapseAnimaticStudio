@echo off
rem Builds dist\SynapseAnimaticStudio.exe and the drawing engine next to it
rem Needs the .NET SDK and Visual Studio (or its Build Tools) with the C++ workload
cd /d "%~dp0"
call engine\build.cmd ..\..\dist || exit /b 1
dotnet build app\SynapseAnimaticStudio.csproj -c Release -nologo -v q
