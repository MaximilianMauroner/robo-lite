#!/bin/sh
set -eu
mcs -platform:x64 -target:winexe -optimize+ -win32icon:Door.ico -r:System.Drawing -r:System.Windows.Forms -r:System.IO.Compression -r:Microsoft.CSharp -r:System.IO.Compression.FileSystem -r:System.Web.Extensions -out:RoboLiteSetup.exe Setup.cs Manusa.cs Apk.cs Runtime.cs Bootstrap.cs AppWindow.cs Updates.cs UpdateDialog.cs Layout.cs SimpleSetup.cs Errors.cs Errors.Generated.cs
