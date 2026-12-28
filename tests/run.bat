@echo off
setlocal
cd /d "%~dp0.."
set "testfile=%TEMP%\MemoryBoosterTest-%RANDOM%-%RANDOM%.exe"
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /target:exe /main:MemoryBooster.Tests /optimize+ /out:"%testfile%" /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll src\*.cs tests\Tests.cs
if errorlevel 1 exit /b 1
"%testfile%" %*
set "rc=%errorlevel%"
del /q "%testfile%"
exit /b %rc%
