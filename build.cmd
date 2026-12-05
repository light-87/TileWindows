@echo off
rem Builds TileWindows.exe with the C# compiler that ships with Windows (.NET Framework 4.x).
rem No Visual Studio, no SDK, no NuGet.
setlocal
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" (
  echo Can't find %CSC%
  exit /b 1
)
"%CSC%" /nologo /optimize+ /target:winexe /platform:x64 /win32icon:"%~dp0src\TileWindows.ico" /win32manifest:"%~dp0src\TileWindows.manifest" /out:"%~dp0TileWindows.exe" "%~dp0src\TileWindows.cs"
if errorlevel 1 exit /b 1
echo Built %~dp0TileWindows.exe
