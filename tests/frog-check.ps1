param([string]$Frames)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = Split-Path $PSScriptRoot -Parent
& (Join-Path $root 'frog.ps1') -LoadOnly
$temp = Join-Path ([IO.Path]::GetTempPath()) ('frog-' + [guid]::NewGuid().ToString('N'))
function Assert($ok, [string]$message) { if (-not $ok) { throw $message } }
function Refused([scriptblock]$action) {
    try { $null = & $action }
    catch { return $true }
    return $false
}
function Click($button) {
    $button.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
}
function Pump([int]$ms) {
    $loop = [Windows.Threading.DispatcherFrame]::new()
    $timer = [Windows.Threading.DispatcherTimer]::new()
    $timer.Interval = [timespan]::FromMilliseconds($ms)
    $timer.Add_Tick({$loop.Continue = $false})
    $timer.Start()
    [Windows.Threading.Dispatcher]::PushFrame($loop)
    $timer.Stop()
}

# 使用虚构数据与隔离目录，不对本机资源管理器调用写入接口。
$a = [SunFrog.Run]::Sample(1000,600)
$b = [SunFrog.Run]::Sample(1000,600)
$a.Check($b)
foreach ($item in $a.Tiles) { $item.Kind = 'Z'; $item.Name = 'Sample ' + $item.Key }
$a.Tiles[0].Name = 'Alpha'
$a.Tiles[0].Kind = 'B'
$a.Tiles[1].Name = 'Bravo'
$a.Tiles[1].Kind = 'A'
$names = $a.Sorted($false)
$types = $a.Sorted($true)
Assert ($names.Count -eq 12 -and $names.A.Y -lt $names.B.Y -and $types.A.Y -gt $types.B.Y) '按名称和类型排序未生效'
Assert ($names.A.X -eq $names.B.X -and $names.B.Y - $names.A.Y -eq 86) '网格纵向间距错误'
Assert (@($names.Values | ForEach-Object {"$($_.X),$($_.Y)"} | Sort-Object -Unique).Count -eq 12) '网格重叠'
$a.Backup($temp)
Assert ($a.Matches($b.Previous($temp))) '恢复位置不一致'
$backup = Get-ChildItem -LiteralPath $temp -File
Assert ((Get-Content -LiteralPath $backup.FullName -Raw) -notmatch 'Alpha|Bravo|音乐') '备份出现文件名称'
$b.Tiles[0].Position = [SunFrog.Pixel]::new(50,150)
Assert (Refused {$a.Check($b)}) '图标移动后未拦截提交'
$b.Tiles[0].Key = 'other'
Assert (Refused {$b.Previous($temp)}) '图标变化后未阻止恢复'
$b.AutoArrange = $true
Assert (Refused {$b.Sorted($true)}) '系统自动排列时未拦截'
$b.AutoArrange = $false
$b.Areas = @([Windows.Rect]::new(0,0,76,86))
Assert (Refused {$b.Sorted($true)}) '工作区不足时未拦截'
Assert (Refused {$b.Previous($temp)}) '显示设置变化后未拦截'
Write-Output 'PASS: 网格、两种排序、备份、恢复与桌面变动保护'

$dual = [SunFrog.Run]::Sample(1000,600)
$dual.Areas = @([Windows.Rect]::new(1920,0,1920,1020),[Windows.Rect]::new(0,0,1920,1032))
$dual.Step = [SunFrog.Pixel]::new(95,107)
$dual.Tiles[0].Position = [SunFrog.Pixel]::new(1947,2)
$dual.Tiles[1].Position = [SunFrog.Pixel]::new(1947,109)
$planned = $dual.Sorted($false)
Assert ($planned.A.X -eq 1947 -and $planned.B.X -eq 1947 -and $planned.C.X -lt 1920) '跨屏或图标左侧留白偏移'
foreach ($layout in @($a,$dual)) {
    $r = [SunFrog.Run]::new($layout,$layout.Sorted($false))
    $r.Paused = $true
    $r.Advance(.05)
    Assert ($r.Eaten -eq 0 -and $r.Seconds -eq 0) '暂停没有冻结时间'
    $r.Paused = $false
    $seen = 0
    for ($i=0; $i -lt 3000 -and -not $r.Done; $i++) {
        $old = $r.Head
        $screen = $r.Screen
        $r.Advance(.016)
        if ($screen -eq $r.Screen) { Assert ($r.Head.X -eq $old.X -or $r.Head.Y -eq $old.Y) '移动没有沿直角转向' }
        if ($r.Eaten -gt $seen) {
            $seen++
            Assert ($r.Eaten -eq $seen -and $r.Tail().Length -eq $seen) '每吃一个应增长一节'
        }
    }
    Assert ($r.Done -and $seen -eq 12 -and $r.ShowingGrid) '动画没有完整收尾'
}
Write-Output 'PASS: 双屏、折返、暂停、逐节增长与终点'

$app = [Windows.Application]::new()
$app.ShutdownMode = [Windows.ShutdownMode]::OnExplicitShutdown
$pet = [SunFrog.Companion]::new($temp,$null)
$pet.Show()
try {
    $panel = $pet.Content.Children[0].Child
    Click $panel.Children[2].Children[1]
    Assert ($panel.Children[2].Children[1].Content -match '✓') '排序切换失效'
    Click $panel.Children[4].Children[0]
    Pump 180
    $stage = $app.Windows | Where-Object {$_ -is [SunFrog.Stage]}
    Assert ($stage.IsVisible -and !$pet.IsVisible -and $stage.ActualWidth -gt 250) '试吃未打开'
    $bar = $stage.Content.Children[1].Child
    Click $bar.Children[1]
    Click $bar.Children[2]
    Assert ($stage.Content.Children[0].Paused -and $stage.Content.Children[0].Speed -eq 2) '控制栏暂停或调速失败'
    Click $bar.Children[3]
    Assert ($pet.IsVisible -and $panel.Children[1].Text -match '取消') '取消未回到面板'
    Click $panel.Children[4].Children[0]
    $stage = $app.Windows | Where-Object {$_ -is [SunFrog.Stage]}
    $stage.Content.Children[0].Speed = 80
    Pump 1800
    Assert ($pet.IsVisible -and $panel.Children[1].Text -match '试吃完成') '试吃结束未回到面板'
    Assert (@(Get-ChildItem -LiteralPath $temp -File).Count -eq 1) '试吃修改了备份'
} finally { $pet.Close() }
Write-Output 'PASS: 真实窗口的切换、调速、取消、完整试吃不写入布局'

# 可选预览只导出虚构数据。帧由正式界面的绘制代码生成。
if ($Frames) {
    New-Item -ItemType Directory -Path $Frames | Out-Null
    $width = 960; $height = 560
    $sample = [SunFrog.Run]::Sample($width,$height)
    $game = [SunFrog.Run]::new($sample,$sample.Sorted($false))
    $view = [SunFrog.Stage]::new($game,$true)
    $null = [Windows.Interop.WindowInteropHelper]::new($view).EnsureHandle()
    $box = New-Object Windows.Controls.Border
    $box.Background = $view.Background
    $node = $view.Content
    $view.Content = $null
    $box.Child = $node
    $refresh = $view.GetType().GetMethod('Refresh',[Reflection.BindingFlags]'NonPublic,Instance')
    for ($i=0; $i -lt 400 -and !$game.Done; $i++) {
        $game.Advance(.05)
        $null = $refresh.Invoke($view,$null)
        $box.Measure([Windows.Size]::new($width,$height))
        $box.Arrange([Windows.Rect]::new(0,0,$width,$height))
        $box.UpdateLayout()
        $bmp = [Windows.Media.Imaging.RenderTargetBitmap]::new($width,$height,96,96,[Windows.Media.PixelFormats]::Pbgra32)
        $bmp.Render($box)
        $enc = New-Object Windows.Media.Imaging.PngBitmapEncoder
        $enc.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bmp))
        $out = [IO.File]::Open((Join-Path $Frames ('{0:D4}.png' -f $i)),[IO.FileMode]::CreateNew)
        try { $enc.Save($out) } finally { $out.Dispose() }
    }
    $view.Close()
}
$app.Shutdown()
Write-Output 'FROG PASSED'
