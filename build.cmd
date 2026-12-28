@echo off
setlocal
cd /d "%~dp0"
set "CSC=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
set "FLAGS=/nologo /codepage:65001 /platform:x64 /optimize+ /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.IO.Compression.dll /r:Microsoft.CSharp.dll /r:System.IO.Compression.FileSystem.dll /r:System.Web.Extensions.dll"
set "SRC=Setup.cs GuideControls.cs AppLifetime.cs Taskbar.cs Cleanup.cs Transfer.cs Archive.cs LiveImage.cs Preparation.cs Packages.Generated.cs WorkProgress.cs Manusa.cs Apk.cs Runtime.cs Bootstrap.cs AppWindow.cs Updates.cs UpdateDialog.cs Layout.cs SimpleSetup.cs Errors.cs Errors.Generated.cs"
"%CSC%" %FLAGS% /target:winexe /win32icon:Door.ico /out:RoboLite.exe %SRC% || exit /b 1
if /i "%~1"=="release" (
    makensis.exe Installer.nsi
    exit /b
)
if /i not "%~1"=="test" exit /b 0
"%CSC%" %FLAGS% /main:ErrorsTest /out:ErrorsTest.exe %SRC% tests\ErrorsTest.cs || exit /b 1
ErrorsTest.exe
