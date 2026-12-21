@echo off
rem Builds THUGProContentManager.exe with the C# compiler that comes with Windows, after running the tests.
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
set "ZIP=/r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll"
if not exist build mkdir build
"%CSC%" /nologo /warn:4 %ZIP% /out:build\Tests.exe Core.cs Import.cs Tests.cs || exit /b 1
build\Tests.exe || exit /b 1
"%CSC%" /nologo /warn:4 /optimize /target:winexe %ZIP% /win32manifest:app.manifest /win32icon:app.ico /resource:app.ico /out:THUGProContentManager.exe Core.cs Import.cs Ui.cs ImportUi.cs || exit /b 1
echo BUILD OK
