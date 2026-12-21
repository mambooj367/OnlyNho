; Build with NSIS 3.11 or later, after publishing the self-contained win-x64 app.
Target amd64-unicode
Unicode true
RequestExecutionLevel user
ManifestDPIAware true
SetCompressor /SOLID lzma
SetCompressorDictSize 16
!include "MUI2.nsh"
!include "WinVer.nsh"

!define VERSION "3.0.0"
!define ARP "Software\Microsoft\Windows\CurrentVersion\Uninstall\OnlyNho"
!ifndef APP
  !define APP "..\artifacts\win-x64\OnlyNho.exe"
!endif
!ifndef OUTPUT
  !define OUTPUT "..\artifacts\OnlyNho-Setup-${VERSION}-Win64.exe"
!endif

Name "OnlyNho"
OutFile "${OUTPUT}"
InstallDir "$LOCALAPPDATA\Programs\OnlyNho"
BrandingText "OnlyNho ${VERSION}  ·  Windows x64"
VIProductVersion "${VERSION}.0"
VIAddVersionKey "ProductName" "OnlyNho"
VIAddVersionKey "ProductVersion" "${VERSION}"
VIAddVersionKey "FileDescription" "OnlyNho Setup"
VIAddVersionKey "FileVersion" "${VERSION}.0"
VIAddVersionKey "LegalCopyright" "OnlyNho"

!define MUI_ICON "..\OnlyNho\Assets\app.ico"
!define MUI_UNICON "..\OnlyNho\Assets\app.ico"
!define MUI_WELCOMEPAGE_TITLE "Cài đặt OnlyNho ${VERSION}"
!define MUI_WELCOMEPAGE_TEXT "OnlyNho sẽ được cài cho tài khoản Windows hiện tại và xuất hiện trong menu Start.$\r$\n$\r$\nThư mục cài đặt$\r$\n$INSTDIR$\r$\n$\r$\nNếu OnlyNho đang chạy, hãy lưu tài liệu và đóng ứng dụng trước khi cài."
!define MUI_WELCOMEPAGE_BUTTON "Cài đặt"
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_INSTFILES
!define MUI_FINISHPAGE_TITLE "Đã cài đặt OnlyNho"
!define MUI_FINISHPAGE_TEXT "Bạn có thể mở OnlyNho từ menu Start."
!define MUI_FINISHPAGE_RUN "$INSTDIR\OnlyNho.exe"
!define MUI_FINISHPAGE_RUN_TEXT "Mở OnlyNho"
!define MUI_FINISHPAGE_SHOWREADME
!define MUI_FINISHPAGE_SHOWREADME_TEXT "Tạo lối tắt trên màn hình nền"
!define MUI_FINISHPAGE_SHOWREADME_FUNCTION DesktopShortcut
!define MUI_FINISHPAGE_SHOWREADME_NOTCHECKED
!insertmacro MUI_PAGE_FINISH
!define MUI_UNCONFIRMPAGE_TEXT_TOP "Gỡ OnlyNho khỏi tài khoản Windows hiện tại? Bản nháp và tài liệu đã lưu sẽ được giữ lại."
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "Vietnamese"

Function .onInit
  ${IfNot} ${AtLeastWin10}
    MessageBox MB_OK|MB_ICONSTOP "OnlyNho cần Windows 10 hoặc mới hơn." /SD IDOK
    Abort
  ${EndIf}
FunctionEnd

Function DesktopShortcut
  CreateShortcut "$DESKTOP\OnlyNho.lnk" "$INSTDIR\OnlyNho.exe"
  IfErrors +2
  WriteRegDWORD HKCU "${ARP}" "DesktopShortcut" 1
FunctionEnd

Section "OnlyNho" SEC_APP
  SetOutPath "$INSTDIR"
  SetOverwrite on
  File /oname=OnlyNho.exe "${APP}"
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  CreateShortcut "$SMPROGRAMS\OnlyNho.lnk" "$INSTDIR\OnlyNho.exe"
  WriteRegStr HKCU "${ARP}" "DisplayName" "OnlyNho"
  WriteRegStr HKCU "${ARP}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKCU "${ARP}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${ARP}" "DisplayIcon" "$INSTDIR\OnlyNho.exe,0"
  WriteRegStr HKCU "${ARP}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegStr HKCU "${ARP}" "QuietUninstallString" '"$INSTDIR\Uninstall.exe" /S'
  SectionGetSize ${SEC_APP} $0
  WriteRegDWORD HKCU "${ARP}" "EstimatedSize" $0
  WriteRegDWORD HKCU "${ARP}" "NoModify" 1
  WriteRegDWORD HKCU "${ARP}" "NoRepair" 1
  IfErrors 0 +3
    MessageBox MB_OK|MB_ICONSTOP "Không thể hoàn tất cài đặt. Hãy kiểm tra quyền ghi và thử lại." /SD IDOK
    Abort
SectionEnd

Section "Uninstall"
  ClearErrors
  Delete "$INSTDIR\OnlyNho.exe"
  IfErrors 0 +3
    MessageBox MB_OK|MB_ICONSTOP "Hãy đóng OnlyNho rồi thử gỡ lại." /SD IDOK
    Abort
  ReadRegDWORD $0 HKCU "${ARP}" "DesktopShortcut"
  ${If} $0 == 1
    Delete "$DESKTOP\OnlyNho.lnk"
  ${EndIf}
  Delete "$SMPROGRAMS\OnlyNho.lnk"
  DeleteRegKey HKCU "${ARP}"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
SectionEnd
