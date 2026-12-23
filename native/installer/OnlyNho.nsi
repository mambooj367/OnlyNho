; NSIS 3.11+, amd64 Unicode. Build the UI plug-in first (see build.sh).
Target amd64-unicode
Unicode true
RequestExecutionLevel user
ManifestDPIAware true
XPStyle on
SetCompressor /SOLID lzma
SetCompressorDictSize 16
!include "WinVer.nsh"
!include "LogicLib.nsh"
!addplugindir /amd64-unicode "..\artifacts\installer"

!define VERSION "3.1.1"
!ifdef PREVIEW
  !define PRODUCT "OnlyNho Graph Preview"
  !define BADGE "${VERSION}  ·  Bản thử nghiệm"
!else
  !define PRODUCT "OnlyNho"
  !define BADGE "Phiên bản ${VERSION}"
!endif
!define ARP "Software\Microsoft\Windows\CurrentVersion\Uninstall\${PRODUCT}"
!ifndef APP
  !define APP "..\artifacts\win-x64\OnlyNho.exe"
!endif
!ifndef OUTPUT
  !define OUTPUT "..\artifacts\OnlyNho-Setup-${VERSION}-Win64.exe"
!endif

Name "${PRODUCT}"
OutFile "${OUTPUT}"
InstallDir "$LOCALAPPDATA\Programs\${PRODUCT}"
InstallDirRegKey HKCU "${ARP}" "InstallLocation"
Icon "..\OnlyNho\Assets\app.ico"
UninstallIcon "..\OnlyNho\Assets\app.ico"
VIProductVersion "${VERSION}.0"
VIAddVersionKey "ProductName" "${PRODUCT}"
VIAddVersionKey "ProductVersion" "${VERSION}"
VIAddVersionKey "FileDescription" "${PRODUCT} Setup"
VIAddVersionKey "FileVersion" "${VERSION}.0"
VIAddVersionKey "LegalCopyright" "OnlyNho"

Page instfiles
UninstPage instfiles
LoadLanguageFile "${NSISDIR}\Contrib\Language files\Vietnamese.nlf"
Var Interactive
Var DesktopLink
Var PreviousDir
Var Leftovers

; NSIS owns all file/registry operations. The UI waits for explicit confirmation
; before the section starts. /S skips the plug-in and keeps existing shortcuts.
!macro StartWizard
  ${IfNot} ${Silent}
    InitPluginsDir
    File /oname=$PLUGINSDIR\logo.png "..\OnlyNho\Assets\header.png"
    StrCpy $1 "${BADGE}"
    StrCpy $2 "$PLUGINSDIR\logo.png"
    StrCpy $3 "$INSTDIR"
    StrCpy $4 "$DesktopLink"
    StrCpy $5 "${PRODUCT}"
    StrCpy $6 "$PreviousDir"
    OnlyNhoUI::Begin /NOUNLOAD
    ${If} $0 == "cancel"
      SetErrorLevel 1
      Quit
    ${ElseIf} $0 != "confirmed"
      MessageBox MB_ICONSTOP "Không thể mở giao diện cài đặt OnlyNho."
      Abort
    ${EndIf}
    StrCpy $DesktopLink "$4"
    StrCpy $INSTDIR "$3"
    StrCpy $Interactive 1
    ; The plug-in displays progress and the result instead of the NSIS pages.
    SetSilent silent
  ${EndIf}
!macroend

Function .onInit
  ${IfNot} ${AtLeastWin10}
    MessageBox MB_OK|MB_ICONSTOP "OnlyNho cần Windows 10 hoặc mới hơn." /SD IDOK
    Abort
  ${EndIf}
  StrCpy $0 "install"
  ${If} ${FileExists} "$INSTDIR\OnlyNho.exe"
    StrCpy $0 "update"
    ReadRegStr $1 HKCU "${ARP}" "InstallLocation"
    ReadRegStr $2 HKCU "${ARP}" "UninstallString"
    ${If} $1 == "$INSTDIR"
    ${AndIf} $2 == '"$INSTDIR\Uninstall.exe"'
    ${AndIf} ${FileExists} "$INSTDIR\Uninstall.exe"
      StrCpy $PreviousDir "$INSTDIR"
    ${EndIf}
    ReadRegDWORD $DesktopLink HKCU "${ARP}" "DesktopShortcut"
    ClearErrors ; The previous installation may have no optional shortcut.
    ${IfNot} ${FileExists} "$DESKTOP\${PRODUCT}.lnk"
      StrCpy $DesktopLink 0
    ${EndIf}
  ${EndIf}
  !insertmacro StartWizard
FunctionEnd

Function un.onInit
  StrCpy $0 "remove"
  !insertmacro StartWizard
FunctionEnd

!macro ResultCallbacks prefix callback
  Function ${callback}Failed
    ${If} $Interactive == 1
      StrCpy $0 "failed"
      OnlyNhoUI::Finish
    ${EndIf}
  FunctionEnd

  Function ${callback}Success
    ${If} $Interactive == 1
      StrCpy $0 "done"
      ${If} $Leftovers == 1
        StrCpy $0 "partial"
      ${EndIf}
      OnlyNhoUI::Finish
      !if "${prefix}" == ""
        ${If} $0 == "launch"
          ClearErrors
          Exec '"$INSTDIR\OnlyNho.exe"'
          ${If} ${Errors}
            SetSilent normal
            MessageBox MB_ICONEXCLAMATION "Không thể mở OnlyNho. Hãy thử mở từ menu Start."
          ${EndIf}
        ${EndIf}
      !endif
    ${EndIf}
  FunctionEnd
!macroend
!insertmacro ResultCallbacks "" ".onInst"
!insertmacro ResultCallbacks "un" "un.onUninst"

Section "OnlyNho" SEC_APP
  ClearErrors
  SetOutPath "$INSTDIR"
  IfErrors 0 +2
    Abort
  ${If} $PreviousDir != ""
  ${AndIf} $PreviousDir != "$INSTDIR"
    IfFileExists "$INSTDIR\OnlyNho.exe" 0 +2
      Abort
    IfFileExists "$INSTDIR\Uninstall.exe" 0 +2
      Abort
  ${EndIf}
  SetOverwrite try
  File /oname=OnlyNho.exe "${APP}"
  IfErrors 0 +2
    Abort
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  CreateShortcut "$SMPROGRAMS\${PRODUCT}.lnk" "$INSTDIR\OnlyNho.exe"
  WriteRegStr HKCU "${ARP}" "DisplayName" "${PRODUCT}"
  WriteRegStr HKCU "${ARP}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKCU "${ARP}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${ARP}" "DisplayIcon" "$INSTDIR\OnlyNho.exe,0"
  WriteRegStr HKCU "${ARP}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegStr HKCU "${ARP}" "QuietUninstallString" '"$INSTDIR\Uninstall.exe" /S'
  SectionGetSize ${SEC_APP} $0
  WriteRegDWORD HKCU "${ARP}" "EstimatedSize" $0
  WriteRegDWORD HKCU "${ARP}" "NoModify" 1
  WriteRegDWORD HKCU "${ARP}" "NoRepair" 1
  ${If} ${Errors}
    Abort
  ${EndIf}
  ${If} $Interactive == 1
    ${If} $DesktopLink == 1
      CreateShortcut "$DESKTOP\${PRODUCT}.lnk" "$INSTDIR\OnlyNho.exe"
      IfErrors 0 +2
        Abort
      WriteRegDWORD HKCU "${ARP}" "DesktopShortcut" 1
    ${Else}
      ReadRegDWORD $0 HKCU "${ARP}" "DesktopShortcut"
      ClearErrors
      ${If} $0 == 1
        Delete "$DESKTOP\${PRODUCT}.lnk"
        IfErrors 0 +2
          Abort
        DeleteRegValue HKCU "${ARP}" "DesktopShortcut"
      ${EndIf}
    ${EndIf}
  ${EndIf}
  ; Retire only the registered installation after the new copy succeeds.
  ${If} $PreviousDir != ""
  ${AndIf} $PreviousDir != "$INSTDIR"
    ${If} $Interactive == 1
      OnlyNhoUI::Relocate /NOUNLOAD
    ${EndIf}
    Delete "$PreviousDir\Uninstall.exe"
    Delete "$PreviousDir\OnlyNho.exe"
    ClearErrors
    RMDir "$PreviousDir"
    ${If} ${Errors}
      StrCpy $Leftovers 1
    ${EndIf}
  ${EndIf}
SectionEnd

Section "Uninstall"
  ClearErrors
  Delete "$INSTDIR\OnlyNho.exe"
  IfErrors 0 +2
    Abort
  ReadRegDWORD $0 HKCU "${ARP}" "DesktopShortcut"
  ClearErrors
  ${If} $0 == 1
    Delete "$DESKTOP\${PRODUCT}.lnk"
  ${EndIf}
  Delete "$SMPROGRAMS\${PRODUCT}.lnk"
  DeleteRegKey HKCU "${ARP}"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
SectionEnd
