@echo off
rem Builds dist\SynapseAnimaticStudio.exe
cd /d "%~dp0"
dotnet build src\SynapseAnimaticStudio.csproj -c Release -nologo -v q
