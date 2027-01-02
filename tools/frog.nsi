Unicode true
!include "MUI2.nsh"
!include "LogicLib.nsh"
!include "WinVer.nsh"
!include "x64.nsh"
!define APPKEY "Software\MilkFrog"
!define REMOVEKEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\MilkFrog"
!define LOGINKEY "Software\Microsoft\Windows\CurrentVersion\Run"

Name "奶油蛙"
Caption "奶油蛙 安装"
UninstallCaption "奶油蛙 卸载"
BrandingText "奶油蛙  ${APP_VERSION}"
OutFile "${OUTPUT_FILE}"
InstallDir "$LOCALAPPDATA\Programs\MilkFrog"
RequestExecutionLevel user
SetCompressor /SOLID lzma
CRCCheck on
VIProductVersion "${APP_VERSION}.0"
VIAddVersionKey /LANG=2052 "ProductName" "奶油蛙"
VIAddVersionKey /LANG=2052 "FileDescription" "奶油蛙安装程序"
VIAddVersionKey /LANG=2052 "FileVersion" "${APP_VERSION}"
VIAddVersionKey /LANG=2052 "ProductVersion" "${APP_VERSION}"
VIAddVersionKey /LANG=2052 "LegalCopyright" "奶油蛙"
!define MUI_ICON "${APP_ICON}"
!define MUI_UNICON "${APP_ICON}"
!define MUI_ABORTWARNING
!define MUI_WELCOMEPAGE_TITLE "欢迎安装奶油蛙"
!define MUI_WELCOMEPAGE_TEXT "一只会整理桌面的奶油蛙。$\r$\n$\r$\n安装后，双击桌面上的奶油蛙就能开始互动。右键小蛙可打开计时、提醒和跨屏散步。$\r$\n$\r$\n仅为当前用户安装。"
!define MUI_FINISHPAGE_RUN
!define MUI_FINISHPAGE_RUN_FUNCTION "StartFrog"
!define MUI_FINISHPAGE_RUN_TEXT "打开奶油蛙"
!insertmacro MUI_PAGE_WELCOME
Page custom DataPage DataPageLeave
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "SimpChinese"

Var Guard
Var DataRoot
Var ImportCheck
Var ImportInput
Var ImportFolder

; 安装和程序入口使用同一个会话事件，避免升级时替换运行中的程序。
!macro GuardInstall
    SetShellVarContext current
    ${If} ${RunningX64}
        SetRegView 64
    ${EndIf}
    System::Call 'kernel32::CreateEventW(p 0, i 0, i 0, w "Local\MilkFrog.Wake") p .r0 ?e'
    Pop $1
    ${If} $0 == 0
    ${OrIf} $1 == 183
        MessageBox MB_OK|MB_ICONEXCLAMATION "请先退出奶油蛙和其他安装窗口。" /SD IDOK
        SetErrorLevel 2
        Abort
    ${EndIf}
    StrCpy $Guard $0
!macroend

Function CheckFolder
    ; 固定安装到当前用户的独立程序目录，拒绝覆盖非本产品文件夹。
    StrCpy $INSTDIR "$LOCALAPPDATA\Programs\MilkFrog"
    ReadRegStr $0 HKCU "${APPKEY}" "InstallLocation"
    StrCmp $0 "$INSTDIR" done
    StrCmp $0 "" 0 conflict
    IfFileExists "$INSTDIR\*.*" conflict done
    conflict:
        MessageBox MB_OK|MB_ICONSTOP "奶油蛙的安装目录已被占用，请先检查该目录。$\r$\n$INSTDIR" /SD IDOK
        SetErrorLevel 3
        Abort
    done:
FunctionEnd

Function .onInit
    ${IfNot} ${AtLeastWin10}
        MessageBox MB_OK "需要 Windows 10 或 Windows 11。" /SD IDOK
        SetErrorLevel 3
        Abort
    ${EndIf}
    !insertmacro GuardInstall
    Call CheckFolder
    StrCpy $DataRoot "$LOCALAPPDATA\MilkFrog\data"
    StrCpy $ImportFolder ""
FunctionEnd

Function StartFrog
    System::Call 'kernel32::CloseHandle(p $Guard)'
    Exec '"$INSTDIR\奶油蛙.exe"'
FunctionEnd

Function DataPage
    !insertmacro MUI_HEADER_TEXT "奶油蛙的设置" "可以直接安装，也可以带上原有的小蛙偏好。"
    nsDialogs::Create 1018
    Pop $0
    ${NSD_CreateLabel} 0 0 100% 42u "程序位置$\r$\n$INSTDIR$\r$\n升级或卸载会保留本地偏好和桌面布局备份。"
    Pop $0
    IfFileExists "$DataRoot\frog-settings.json" existing
    ${NSD_CreateCheckbox} 0 53u 100% 14u "从旧版 data 文件夹复制奶油蛙的设置（可选）"
    Pop $ImportCheck
    ${NSD_CreateDirRequest} 0 74u 78% 14u "$ImportFolder"
    Pop $ImportInput
    ${NSD_CreateBrowseButton} 80% 74u 20% 14u "浏览…"
    Pop $0
    ${NSD_OnClick} $0 Browse
    ${NSD_CreateLabel} 0 102u 100% 30u "只复制 frog-settings.json。原文件保留，开机自启可在小蛙的设置中另行开启。"
    Pop $0
    Goto show
    existing:
        ${NSD_CreateLabel} 0 55u 100% 30u "已找到奶油蛙的设置，本次安装将直接沿用。"
        Pop $0
    show:
    nsDialogs::Show
FunctionEnd

Function Browse
    nsDialogs::SelectFolderDialog "选择包含 frog-settings.json 的目录" "$ImportFolder"
    Pop $0
    ${If} $0 != error
        ${NSD_SetText} $ImportInput "$0"
        ${NSD_Check} $ImportCheck
    ${EndIf}
FunctionEnd

Function DataPageLeave
    StrCpy $ImportFolder ""
    IfFileExists "$DataRoot\frog-settings.json" done
    ${NSD_GetState} $ImportCheck $0
    ${If} $0 == ${BST_CHECKED}
        ${NSD_GetText} $ImportInput $ImportFolder
        StrCmp $ImportFolder "" missing
        IfFileExists "$ImportFolder\frog-settings.json" done
        missing:
        MessageBox MB_OK|MB_ICONEXCLAMATION "所选目录没有 frog-settings.json，请重新选择或取消勾选。"
        Abort
    ${EndIf}
    done:
FunctionEnd

Section "奶油蛙"
    Call CheckFolder
    ${If} $ImportFolder != ""
        CreateDirectory "$DataRoot"
        ; 最后一个参数禁止覆盖，避免在向导打开期间替换新生成的设置。
        System::Call 'kernel32::CopyFileW(w "$ImportFolder\frog-settings.json", w "$DataRoot\frog-settings.json", i 1) i .r0'
        ${If} $0 == 0
            MessageBox MB_OK|MB_ICONSTOP "未能复制设置。请检查目录权限，或重新运行并取消导入。" /SD IDOK
            SetErrorLevel 4
            Abort
        ${EndIf}
    ${EndIf}
    SetOutPath "$INSTDIR"
    File "${PAYLOAD}\奶油蛙.exe"
    File "${PAYLOAD}\NSIS-LICENSE.txt"
    WriteUninstaller "$INSTDIR\卸载奶油蛙.exe"
    WriteRegStr HKCU "${APPKEY}" "InstallLocation" "$INSTDIR"
    WriteRegStr HKCU "${REMOVEKEY}" "DisplayName" "奶油蛙"
    WriteRegStr HKCU "${REMOVEKEY}" "DisplayVersion" "${APP_VERSION}"
    WriteRegStr HKCU "${REMOVEKEY}" "Publisher" "奶油蛙"
    WriteRegStr HKCU "${REMOVEKEY}" "DisplayIcon" "$INSTDIR\奶油蛙.exe"
    WriteRegStr HKCU "${REMOVEKEY}" "InstallLocation" "$INSTDIR"
    WriteRegStr HKCU "${REMOVEKEY}" "UninstallString" '$\"$INSTDIR\卸载奶油蛙.exe$\"'
    WriteRegStr HKCU "${REMOVEKEY}" "QuietUninstallString" '$\"$INSTDIR\卸载奶油蛙.exe$\" /S'
    WriteRegDWORD HKCU "${REMOVEKEY}" "NoModify" 1
    WriteRegDWORD HKCU "${REMOVEKEY}" "NoRepair" 1
    ClearErrors
    CreateShortcut "$DESKTOP\奶油蛙.lnk" "$INSTDIR\奶油蛙.exe" "" "$INSTDIR\奶油蛙.exe" 0
    CreateShortcut "$SMPROGRAMS\奶油蛙.lnk" "$INSTDIR\奶油蛙.exe" "" "$INSTDIR\奶油蛙.exe" 0
    ${If} ${Errors}
        MessageBox MB_OK|MB_ICONEXCLAMATION "快捷方式创建失败。可以直接打开 $INSTDIR\奶油蛙.exe。" /SD IDOK
        SetErrorLevel 5
    ${EndIf}
SectionEnd

Function un.onInit
    !insertmacro GuardInstall
    ReadRegStr $0 HKCU "${APPKEY}" "InstallLocation"
    ${If} $0 != "$INSTDIR"
    ${OrIf} $0 != "$LOCALAPPDATA\Programs\MilkFrog"
        MessageBox MB_OK|MB_ICONSTOP "请从奶油蛙原安装位置卸载。" /SD IDOK
        SetErrorLevel 3
        Abort
    ${EndIf}
FunctionEnd

Section "Uninstall"
    ; 仅在用户发起卸载时处理本安装的程序文件，保留独立数据目录。
    ReadRegStr $0 HKCU "${LOGINKEY}" "奶油蛙"
    StrCmp $0 '"$INSTDIR\奶油蛙.exe" --at-login' 0 +2
    DeleteRegValue HKCU "${LOGINKEY}" "奶油蛙"
    Delete "$DESKTOP\奶油蛙.lnk"
    Delete "$SMPROGRAMS\奶油蛙.lnk"
    Delete "$INSTDIR\奶油蛙.exe"
    Delete "$INSTDIR\NSIS-LICENSE.txt"
    Delete "$INSTDIR\卸载奶油蛙.exe"
    RMDir "$INSTDIR"
    DeleteRegKey HKCU "${REMOVEKEY}"
    DeleteRegKey HKCU "${APPKEY}"
SectionEnd
