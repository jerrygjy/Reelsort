@echo off
setlocal
set "FW=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%FW%\csc.exe" set "FW=%WINDIR%\Microsoft.NET\Framework\v4.0.30319"
if not exist "%FW%\csc.exe" (
  echo Could not find the .NET Framework C# compiler. It ships with Windows 10/11 - check "Turn Windows features on or off" for .NET Framework 4.8.
  pause & exit /b 1
)
cd /d "%~dp0"
"%FW%\csc.exe" /nologo /target:winexe /optimize+ /out:ReelSort.exe /lib:"%FW%\WPF" /r:PresentationCore.dll /r:PresentationFramework.dll /r:WindowsBase.dll /r:System.Xaml.dll /r:System.Core.dll /r:System.Windows.Forms.dll /r:Microsoft.VisualBasic.dll ReelSort.cs
if errorlevel 1 ( echo. & echo BUILD FAILED - copy the messages above and report them as an issue. & pause & exit /b 1 )
echo.
echo Built ReelSort.exe
start "" "%~dp0ReelSort.exe"
