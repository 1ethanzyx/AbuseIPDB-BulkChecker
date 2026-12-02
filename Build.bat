@echo off
setlocal
cd /d "%~dp0"

rem Uses the C# compiler that ships with Windows (.NET Framework 4.x) - nothing to install.
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
    echo Could not find the .NET Framework 4 C# compiler.
    pause
    exit /b 1
)

rem Compile whichever .cs file is in this folder, whatever it is called.
if not exist "*.cs" (
    echo No .cs file found in:
    echo   %CD%
    echo.
    echo Put the AbuseIPChecker source file in this folder. Make sure it ends in .cs
    echo and not .cs.txt - in File Explorer, View ^> Show ^> File name extensions.
    echo.
    echo Files currently in this folder:
    dir /b
    echo.
    pause
    exit /b 1
)

rem Use the logo as the .exe file icon if AbuseIPChecker.ico is next to this script.
set "ICON="
if exist "AbuseIPChecker.ico" set "ICON=/win32icon:AbuseIPChecker.ico"

"%CSC%" /nologo /target:winexe /optimize+ %ICON% /out:AbuseIPChecker.exe ^
    /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll ^
    /r:System.Security.dll /r:System.Web.Extensions.dll ^
    *.cs

if errorlevel 1 (
    echo.
    echo Build failed - see the errors above.
    pause
    exit /b 1
)

echo.
echo Built AbuseIPChecker.exe - double-click it to run.
pause
