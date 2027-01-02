param([switch]$LoadOnly, [switch]$AtLogin)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Initialize-Frog {
    Add-Type -AssemblyName PresentationCore,PresentationFramework,WindowsBase,System.Xaml,System.Windows.Forms
    if ('SunFrog.Companion' -as [type]) { return }
    $references = @([Windows.Window].Assembly.Location, [Windows.Media.Brush].Assembly.Location,
        [Windows.Point].Assembly.Location, [Windows.Forms.Screen].Assembly.Location,
        'System.Drawing', 'System.Xaml', 'System.Core', 'System', 'System.Runtime.Serialization', 'System.Xml')
    $sources = foreach ($name in 'FrogArt','FrogDesktop','FrogRun','FrogWindow','FrogTools','FrogWalk') {
        Join-Path $PSScriptRoot "modules/$name.cs"
    }
    Add-Type -Path $sources -ReferencedAssemblies $references
}
if ($LoadOnly) { Initialize-Frog; return }

# 单独运行小蛙，不读待办和养成存档。重复启动时唤醒原来的小蛙。
$created = $false
$wake = [Threading.EventWaitHandle]::new($false, [Threading.EventResetMode]::AutoReset,
    'Local\XiaoTaiYangFrogWake', [ref]$created)
try {
    if (-not $created) {
        if (-not $AtLogin) { $null = $wake.Set() }
        return
    }
    Initialize-Frog
    Import-Module (Join-Path $PSScriptRoot 'modules/PetPaths.psm1') -Force
    Import-Module (Join-Path $PSScriptRoot 'modules/PetAutoStart.psm1') -Force
    $script:FrogLoginCommand = Get-FrogAutoStartCommand -ApplicationRoot $PSScriptRoot
    $app = [Windows.Application]::new()
    $app.ShutdownMode = [Windows.ShutdownMode]::OnMainWindowClose
    $pet = [SunFrog.Companion]::new((Get-PetDataRoot -ApplicationRoot $PSScriptRoot), $wake)
    $pet.ConfigureStartup(
        [Func[bool]]{ Test-FrogAutoStart -Command $script:FrogLoginCommand },
        [Action[bool]]{ param($enabled) Set-FrogAutoStart -Command $script:FrogLoginCommand -Enabled $enabled },
        $AtLogin.IsPresent)
    $null = $app.Run($pet)
}
catch {
    Add-Type -AssemblyName System.Windows.Forms
    $null = [Windows.Forms.MessageBox]::Show("奶油蛙启动失败，请检查程序文件。$([Environment]::NewLine)$($_.Exception.Message)", '奶油蛙')
}
finally { $wake.Dispose() }
