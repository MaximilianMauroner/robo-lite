#!/bin/sh
set -eu
mcs -platform:x64 -target:winexe -optimize+ -win32icon:Door.ico -r:System.Drawing -r:System.Windows.Forms -r:System.IO.Compression -r:Microsoft.CSharp -r:System.IO.Compression.FileSystem -r:System.Web.Extensions -out:RoboLite.exe Setup.cs GuideControls.cs AppLifetime.cs Taskbar.cs Cleanup.cs Transfer.cs Archive.cs LiveImage.cs Preparation.cs Packages.Generated.cs WorkProgress.cs Manusa.cs Apk.cs Runtime.cs Bootstrap.cs AppWindow.cs Updates.cs UpdateDialog.cs Layout.cs SimpleSetup.cs Errors.cs Errors.Generated.cs
if [ "${1:-}" = release ]; then makensis Installer.nsi; fi
