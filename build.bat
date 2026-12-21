@echo off
rem Builds THUGProContentManager.exe with the C# compiler that comes with Windows, after running the tests.
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist build mkdir build
"%CSC%" /nologo /warn:4 /out:build\Tests.exe Core.cs Tests.cs || exit /b 1
build\Tests.exe || exit /b 1
"%CSC%" /nologo /warn:4 /optimize /target:winexe /win32manifest:app.manifest /out:THUGProContentManager.exe Core.cs Ui.cs || exit /b 1
echo BUILD OK
