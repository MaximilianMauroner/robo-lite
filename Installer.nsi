Unicode true
RequestExecutionLevel user
!include "MUI2.nsh"
!include "LogicLib.nsh"
!include "x64.nsh"
!include "Sections.nsh"
!include "FileFunc.nsh"
!define VERSION "0.0.4"
!define KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\RoboLite"
Name "Robo-Lite"
OutFile "RoboLiteSetup.exe"
InstallDir "$LOCALAPPDATA\Programs\Robo-Lite"
BrandingText "Robo-Lite ${VERSION}"
VIProductVersion "0.0.4.0"
VIAddVersionKey "ProductName" "Robo-Lite"
VIAddVersionKey "FileDescription" "Robo-Lite installieren"
VIAddVersionKey "FileVersion" "${VERSION}"
VIAddVersionKey "LegalCopyright" "Robo-Lite"
!define MUI_ICON "Door.ico"
!define MUI_UNICON "Door.ico"
!define MUI_ABORTWARNING
!define MUI_WELCOMEPAGE_TITLE "Robo-Lite installieren"
!define MUI_WELCOMEPAGE_TEXT "Robo-Lite richtet Android-Apps auf diesem PC ein. Nach der Installation kannst du Manusa eSAT 2.0 auswählen.$\r$\n$\r$\nDas Programm wird für dein Windows-Konto installiert. Du findest es danach im Startmenü."
!define MUI_WELCOMEPAGE_BUTTON "Installieren"
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_INSTFILES
!define MUI_FINISHPAGE_RUN
!define MUI_FINISHPAGE_RUN_FUNCTION Launch
!define MUI_FINISHPAGE_RUN_TEXT "Robo-Lite öffnen"
!insertmacro MUI_PAGE_FINISH
!define MUI_COMPONENTSPAGE_TEXT_TOP "Schließe alle Robo-Lite-Fenster. Wähle aus, ob auch deine Apps und ihre Daten gelöscht werden sollen."
!define MUI_COMPONENTSPAGE_SMALLDESC
!insertmacro MUI_UNPAGE_COMPONENTS
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_UNPAGE_FINISH
!insertmacro MUI_LANGUAGE "German"

Function .onInit
  ${IfNot} ${RunningX64}
    MessageBox MB_ICONSTOP "Robo-Lite benötigt Windows x64." /SD IDOK
    Abort
  ${EndIf}
  StrCpy $INSTDIR "$LOCALAPPDATA\Programs\Robo-Lite"
  SetShellVarContext current
  SetRegView 64
FunctionEnd

Function Launch
  Exec '"$INSTDIR\RoboLite.exe" --setup "$EXEDIR\Manusa-eSAT.apk"'
FunctionEnd

Section "Robo-Lite"
  SetOutPath "$INSTDIR"
  DetailPrint "Schritt 1 von 3 – Programm installieren"
  File "RoboLite.exe"
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  DetailPrint "Schritt 2 von 3 – Startmenü einrichten"
  CreateShortcut "$SMPROGRAMS\Robo-Lite.lnk" "$INSTDIR\RoboLite.exe"
  DetailPrint "Schritt 3 von 3 – Bei Windows anmelden"
  WriteRegStr HKCU "${KEY}" "DisplayName" "Robo-Lite"
  WriteRegStr HKCU "${KEY}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKCU "${KEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${KEY}" "DisplayIcon" "$INSTDIR\RoboLite.exe"
  WriteRegStr HKCU "${KEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegStr HKCU "${KEY}" "QuietUninstallString" '"$INSTDIR\Uninstall.exe" /S'
  WriteRegDWORD HKCU "${KEY}" "NoModify" 1
  WriteRegDWORD HKCU "${KEY}" "NoRepair" 1
  ExecWait '"$INSTDIR\RoboLite.exe" --refresh-size'
SectionEnd

Function un.onInit
  SetShellVarContext current
  SetRegView 64
  StrCpy $INSTDIR "$LOCALAPPDATA\Programs\Robo-Lite"
FunctionEnd

Section "un.Robo-Lite und Verknüpfungen" unProgram
  SectionIn RO
SectionEnd
Section /o "un.Auch Android, Apps und App-Daten löschen" unData
SectionEnd
Section "un.-Remove"
  SetOutPath "$TEMP"
  ${If} ${Silent}
    ${GetParameters} $2
    ClearErrors
    ${GetOptions} $2 "/REMOVEAPPDATA" $3
    ${IfNot} ${Errors}
      !insertmacro SelectSection ${unData}
    ${EndIf}
  ${EndIf}
  ${If} ${SectionIsSelected} ${unData}
    StrCpy $1 "--remove-data"
  ${Else}
    StrCpy $1 "--remove"
  ${EndIf}
  DetailPrint "Schritt 1 von 2 – Auswahl entfernen"
retry:
  ClearErrors
  ExecWait '"$INSTDIR\RoboLite.exe" $1' $0
  IfErrors failed
  StrCmp $0 0 done
failed:
  MessageBox MB_RETRYCANCEL|MB_ICONEXCLAMATION "Schließe Robo-Lite und alle gestarteten Apps. Versuche es danach erneut." /SD IDCANCEL IDRETRY retry
  SetErrorLevel 1
  Abort
done:
  DetailPrint "Schritt 2 von 2 – Programm entfernen"
  Delete "$SMPROGRAMS\Robo-Lite.lnk"
  ClearErrors
  Delete "$INSTDIR\RoboLite.exe"
  IfErrors failed
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
  DeleteRegKey HKCU "${KEY}"
SectionEnd
!insertmacro MUI_UNFUNCTION_DESCRIPTION_BEGIN
  !insertmacro MUI_DESCRIPTION_TEXT ${unProgram} "Entfernt das Programm und seine Verknüpfungen. Deine Apps bleiben für eine spätere Installation erhalten."
  !insertmacro MUI_DESCRIPTION_TEXT ${unData} "Löscht dauerhaft alle von Robo-Lite verwalteten Android-Profile, Anmeldungen und Einstellungen. Eigene APKs und externe Geräte bleiben erhalten."
!insertmacro MUI_UNFUNCTION_DESCRIPTION_END
