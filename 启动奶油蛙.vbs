Option Explicit
Dim shell, folder, host, entry
Set shell = CreateObject("WScript.Shell")
folder = CreateObject("Scripting.FileSystemObject").GetParentFolderName(WScript.ScriptFullName)
host = shell.ExpandEnvironmentStrings("%SystemRoot%") & "\System32\WindowsPowerShell\v1.0\powershell.exe"
entry = folder & "\frog.ps1"
shell.Run """" & host & """ -NoProfile -ExecutionPolicy Bypass -STA -WindowStyle Hidden -File """ & entry & """", 0, False
