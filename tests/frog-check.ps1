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

function New-FrogTestLayout([int]$width, [int]$height) {
    $names = @('照片','旅行','日记','小池塘','下载','画稿','游戏','读书','工作','剪辑','收藏','音乐')
    $x = .09,.09,.09,.23,.23,.4,.4,.4,.56,.7,.7,.86
    $y = .15,.48,.77,.64,.29,.14,.45,.76,.62,.53,.2,.68
    $layout = [SunFrog.Layout]::new()
    $layout.Step = [SunFrog.Pixel]::new(76,86)
    $layout.Areas = @([Windows.Rect]::new(0,0,$width,$height))
    $layout.Windows = $layout.Areas
    $layout.Tiles = @(for ($i = 0; $i -lt $names.Length; $i++) {
        $tile = [SunFrog.Tile]::new()
        $tile.Key = [string][char](65 + $i)
        $tile.Name = $names[$i]
        $tile.Kind = [string]($i % 4)
        $tile.Position = [SunFrog.Pixel]::new([int]($x[$i]*$width),[int]($y[$i]*$height))
        $tile
    })
    return $layout
}

# 使用虚构数据与隔离目录，不对本机资源管理器调用写入接口。
$a = New-FrogTestLayout 1000 600
$b = New-FrogTestLayout 1000 600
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

$dual = New-FrogTestLayout 1000 600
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
    $diagonal = 0
    for ($i=0; $i -lt 3000 -and -not $r.Done; $i++) {
        $old = $r.Head
        $screen = $r.Screen
        $r.Advance(.016)
        if ($screen -eq $r.Screen -and $seen -gt 0 -and $r.Head.X -ne $old.X -and $r.Head.Y -ne $old.Y) { $diagonal++ }
        if ($r.Eaten -gt $seen) {
            $seen++
            Assert ($r.Eaten -eq $seen -and $r.Tail().Length -eq $seen) '每吃一个应增长一节'
        }
    }
    Assert ($r.Done -and $seen -eq 12 -and $r.ShowingGrid) '动画没有完整收尾'
    Assert ($diagonal -gt 5) '图标之间没有斜行'
    if ($layout -eq $a) { Assert ($r.Seconds -lt 7.5) '默认动画速度过慢' }
}
Write-Output 'PASS: 双屏、斜向折返、默认速度、暂停、逐节增长与终点'

# 规则网格上的斜行必须发生在吃完首个图标之后，排除仅入场斜走的假阳性。
$grid = [SunFrog.Layout]::new()
$grid.Step = [SunFrog.Pixel]::new(95,107)
$grid.Areas = @([Windows.Rect]::new(0,0,1920,1020))
$grid.Tiles = @(foreach ($i in 0..42) {
    $tile = [SunFrog.Tile]::new()
    $tile.Name = $tile.Key = "sample-$i"
    $tile.Kind = 'Test'
    $tile.Position = [SunFrog.Pixel]::new((27+95*[Math]::Floor($i/9)),(2+107*($i%9)))
    $tile
})
$duration = 21
foreach ($speed in 1,2,4) {
    $sim = [SunFrog.Run]::new($grid,$grid.Sorted($false))
    $sim.Speed = $speed
    $diagonal = 0
    $targets = @{}
    for ($i=0; $i -lt 1000 -and !$sim.Done; $i++) {
        $prev = $sim.Head
        $count = $sim.Eaten
        $sim.Advance(.016)
        if ($count -gt 0 -and $sim.Head.X -ne $prev.X -and $sim.Head.Y -ne $prev.Y) { $diagonal++ }
        if ($count -ne $sim.Eaten) {
            $targets[$sim.Head.ToString()] = $true
            Assert ($sim.Tail().Length -eq $count+1) '斜行时尾巴增长错误'
        }
    }
    Assert ($sim.Done -and $targets.Count -eq 43 -and $diagonal -gt 30) '网格斜行漏吃或重复'
    Assert ($i*.016 -lt $duration*.7) '倍速没有明显提速'
    $duration = $i*.016
    Write-Output "PASS: 43 个图标，$speed 倍速，$duration 秒"
}

$focus = [SunFrog.FocusClock]::new()
$focus.Start(1,$false)
Assert ($focus.Remaining(1) -eq 1500) '专注默认时长错误'
$focus.Toggle(31)
Assert ($focus.Paused -and $focus.Remaining(2000) -eq 1470 -and !$focus.FinishIfDue(2000)) '暂停时计时提前结束'
$focus.Toggle(2000)
Assert (!$focus.FinishIfDue(3469) -and $focus.FinishIfDue(3470) -and !$focus.FinishIfDue(3471)) '计时结束提醒应只触发一次'
$focus.Start(5000,$true)
Assert ($focus.Resting -and $focus.Remaining(5000) -eq 300) '休息默认时长错误'
$focus.Stop()
Assert (!$focus.Active -and !$focus.FinishIfDue(5500)) '结束计时后仍弹出提醒'
Write-Output 'PASS: 专注、休息、暂停后恢复、手动结束与到点提醒'

Assert (Refused {$focus.StartCountdown(0,0,'空')}) '允许零时长'
Assert (Refused {$focus.StartCountdown(0,604801,'超长')}) '允许超过七天'
$focus.StartCountdown(0,3601,'  泡茶  ')
Assert ($focus.Title -eq '泡茶' -and $focus.Custom -and $focus.Readout(0) -eq '01:00:01') '标题或小时显示错误'
Assert (Refused {$focus.Start(1,$true)}) '休息覆盖了自定义倒计时'
$focus.Toggle(2)
$focus.AddMinute(3)
Assert ($focus.Readout(600) -eq '01:00:59' -and $focus.Duration -eq 3661) '暂停加时错误'
$focus.Toggle(600)
$focus.AddMinute(700)
Assert (!$focus.FinishIfDue(4318) -and $focus.FinishIfDue(4319) -and !$focus.FinishIfDue(4320)) '加时后到点通知重复或提前'
$focus.StartCountdown(0,604800,' ')
$focus.AddMinute(1)
Assert ($focus.Readout(0) -eq '168:00:00' -and $focus.Title -eq '倒计时') '最长计时或默认标题错误'
$interval=[SunFrog.IntervalReminder]::new()
$interval.Set(20,100)
Assert (!$interval.Due(1299) -and $interval.Due(1300) -and $interval.Due(20000) -and !$interval.Due(20001)) '间隔提醒提前或休眠后连续触发'
$interval.Set(0,20001)
Assert (!$interval.Due(100000)) '关闭间隔提醒后仍触发'
Write-Output 'PASS: 自定义时长、标题、计时互斥、暂停加时、七天上限和间隔提醒'

# 用错位屏幕、负坐标及边界任务栏验证横竖两个方向，逐段检查轨迹不会落入屏幕空隙。
function Check-WalkRoute($map, $source, $destination) {
    $rng=[Random]::new(52)
    $p=[Windows.Point]::new(($source.Left+180),($source.Top+180))
    foreach($turn in 1..4){
        $route=$map.Route($p,$true,$rng)
        Assert ($route.Length -eq 3) '相邻屏没有通行路线'
        foreach($q in $route){
            $delta=[Windows.Point]::Subtract($q,$p)
            foreach($j in 1..30){
                $sample=[Windows.Point]::new(($p.X+$delta.X*$j/30),($p.Y+$delta.Y*$j/30))
                $adjust=[Windows.Point]::Subtract($map.Constrain($sample),$sample)
                Assert ($adjust.Length -lt .01) '跨屏轨迹进入不可见区域或存在跳跃'
            }
            $p=$q
        }
        Assert ($destination.Contains($p)) '散步没有进入下一块屏幕'
        $source,$destination=$destination,$source
    }
}
$primary=[Windows.Rect]::new(0,0,1536,864)
$work=[Windows.Rect]::new(0,0,1536,816)
$other=[Windows.Rect]::new(-1920,-110,1920,1080)
$leftWork=[Windows.Rect]::new(-1920,-110,1920,1032)
$walk=[SunFrog.WalkMap]::new(@($primary,$other),@($work,$leftWork))
Check-WalkRoute $walk $work $leftWork
Assert ($walk.Constrain([Windows.Point]::new(-2500,-800)) -eq [Windows.Point]::new(-1858,-48)) '副屏左上角无法贴边'
Assert ($walk.Constrain([Windows.Point]::new(2000,900)) -eq [Windows.Point]::new(1474,754)) '主屏右下角无法贴边或覆盖任务栏'
$upper=[Windows.Rect]::new(640,-900,1440,900)
$upperWork=[Windows.Rect]::new(640,-900,1440,852)
$vertical=[SunFrog.WalkMap]::new(@($primary,$upper),@($work,$upperWork))
Check-WalkRoute $vertical $work $upperWork
$single=[SunFrog.WalkMap]::new(@($primary),@($work))
Assert ($work.Contains($single.Constrain([Windows.Point]::new(-1500,300)))) '拔掉副屏后小蛙没有回到可见屏幕'
Write-Output 'PASS: 贴边、左右屏往返、上下屏往返、避开空隙和副屏断开'

$app = [Windows.Application]::new()
$app.ShutdownMode = [Windows.ShutdownMode]::OnExplicitShutdown
$prefsRoot=Join-Path $temp '小蛙设置'
$pet = [SunFrog.Companion]::new($prefsRoot,$null)
$script:loginEnabled = $false
$readLogin = [Func[bool]]{return $script:loginEnabled}
$writeLogin = [Action[bool]]{param($enabled) $script:loginEnabled=$enabled}
$pet.ConfigureStartup($readLogin,$writeLogin,$false)
$pet.Show()
try {
    $panel = $pet.Content.Children[0].Child
    $companion = $pet.Content.Children[2]
    $tabs = $panel.Children[0].Children[1]
    $area=[Windows.SystemParameters]::WorkArea
    $origin=[Windows.Point]::new(($pet.Left+$pet.Width/2),($pet.Top+$pet.Height-62))
    foreach ($y in @(($area.Top+62), ($area.Bottom-62))) {
        $pet.MovePetTo([Windows.Point]::new(($area.Right-62),$y))
        $pet.Content.UpdateLayout()
        $corner=$companion.TranslatePoint([Windows.Point]::new(62,62),$pet.Content)
        Assert ([Math]::Abs($pet.Left+$corner.X-($area.Right-62)) -lt 2 -and [Math]::Abs($pet.Top+$corner.Y-$y) -lt 2) '面板改变了小蛙的贴边位置'
        $below=$pet.Content.Children[0].VerticalAlignment -eq [Windows.VerticalAlignment]::Bottom
        Assert ($below -eq ($y -lt $area.Top+100)) '面板未根据屏幕边缘翻转'
    }
    $pet.MovePetTo($origin)
    Click $tabs.Children[1]
    $buddy = $panel.Children[5]
    Assert ($buddy.IsVisible -and !$panel.Children[2].IsVisible) '陪伴入口没有切换'
    Click $buddy.Children[3].Children[0]
    Assert ($buddy.Children[2].Text -match '25:00') '专注未开始'
    Click $buddy.Children[3].Children[0]
    Click $buddy.Children[4]
    Assert ($pet.Content.Children[1].IsVisible -and $pet.Content.Children[1].Child.Text -match '暂停') '收起面板后计时状态未显示'
    function Interaction($name) {
        $item = $companion.ContextMenu.Items | Where-Object { $_ -is [Windows.Controls.MenuItem] -and $_.Header -eq $name }
        $item.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.MenuItem]::ClickEvent))
    }
    Interaction '专注与休息…'
    Click $buddy.Children[3].Children[1]
    Assert ($buddy.Children[2].Text -eq '专注计时') '计时停止后面板未恢复'
    Click $buddy.Children[0].Children[1]
    Pump 140
    Assert ($companion.Feeding -and $companion.ReactionAge -lt 2.42 -and !$buddy.IsVisible) '喂食动画未触发'
    Interaction '摸摸'
    Assert (!$companion.Feeding) '摸摸没有中断喂食'
    Interaction '打个盹'
    Assert ($companion.Sleeping -and !$companion.Walking) '未进入休息状态'
    Interaction '自由散步'
    Pump 270
    $area = [Windows.SystemParameters]::WorkArea
    Assert ($companion.Walking -and !$companion.Sleeping) '散步没有唤醒小蛙'
    $center=[Windows.Point]::new(($pet.Left+$pet.Width/2),($pet.Top+$pet.Height/2))
    $safe=$area
    $safe.Inflate(-61,-61)
    Assert ($safe.Contains($center)) '散步时小蛙本体超出工作区'
    Interaction '整理桌面…'
    Assert (!$companion.Walking -and $panel.IsVisible -and !$buddy.IsVisible) '打开整理面板未停止散步'
    Write-Output 'PASS: 陪伴页、计时气泡、喂食、摸摸、打盹、散步与快捷菜单'
    Click $panel.Children[2].Children[1]
    Assert ($panel.Children[2].Children[1].Content -match '✓') '排序切换失效'
    Assert ($panel.Children.Count -eq 8 -and $panel.Children[3].Content -eq '开始吃图标' -and
        $panel.Children[4].Content -eq '恢复上次布局') '整理面板应直接提供开始和恢复'
    Click $tabs.Children[2]
    $edit=$panel.Children[6].Children[0]
    $running=$panel.Children[6].Children[1]
    $minutes=$edit.Children[0].Children[1].Child.Children[1]
    $seconds=$edit.Children[0].Children[2].Child.Children[1]
    $minutes.Text='60'
    Click $edit.Children[4]
    Assert ($edit.IsVisible -and $edit.Children[3].Text -match '59') '无效分钟未拦截'
    Click $edit.Children[1].Children[3]
    Assert ($minutes.Text -eq '30') '快捷时长未填入'
    $edit.Children[2].Children[0].Text='浇花'
    Click $edit.Children[4]
    Click $running.Children[3].Children[0]
    $frozen=$running.Children[1].Text
    Click $running.Children[3].Children[1]
    Assert ($running.IsVisible -and $running.Children[0].Text -match '浇花.*暂停' -and $running.Children[1].Text -ne $frozen) '暂停加时未显示'
    Click $running.Children[3].Children[0]
    Click $running.Children[4].Children[0]
    Assert ($pet.Content.Children[1].Child.Text -match '浇花' -and !$panel.IsVisible) '收起时未显示事项'
    Interaction '倒计时…'
    Click $running.Children[4].Children[1]
    $minutes.Text='00'
    $seconds.Text='01'
    Click $edit.Children[4]
    Pump 1350
    Assert ($edit.IsVisible -and $pet.Content.Children[1].IsVisible -and $pet.Content.Children[1].Child.Text -match '浇花.*时间到') '到点后未显示事项或未恢复编辑器'
    Write-Output 'PASS: 计时页输入、预设、加时、折叠气泡、右键入口和到点反馈'
    Click $tabs.Children[3]
    $settings=$panel.Children[7]
    $auto=$settings.Children[0]
    Assert ($settings.IsVisible -and $auto.IsEnabled -and !$auto.IsChecked) '自启默认状态错误'
    $auto.IsChecked=$true
    Click $auto
    $menuSwitch=$companion.ContextMenu.Items | Where-Object {$_ -is [Windows.Controls.MenuItem] -and $_.Header -eq '开机自启'}
    Assert ($script:loginEnabled -and $menuSwitch.IsChecked) '自启未同步至右键菜单'
    $menuSwitch.IsChecked=$false
    Interaction '开机自启'
    Assert (!$script:loginEnabled -and !$auto.IsChecked) '菜单关闭自启未同步到面板'
    $settings.Children[1].IsChecked=$false
    Click $settings.Children[1]
    $settings.Children[2].IsChecked=$true
    Click $settings.Children[2]
    $settings.Children[3].Children[0].SelectedIndex=1
    $settings.Children[4].Children[0].SelectedIndex=4
    $prefsFile=Join-Path $prefsRoot 'frog-settings.json'
    $prefs=[SunFrog.FrogPreferences]::Load($prefsFile)
    Assert (!$pet.Topmost -and $prefs.Unpinned -and $prefs.Chime -and $prefs.WaterMinutes -eq 20 -and $prefs.StretchMinutes -eq 60) '置顶、提示音或间隔未分开保存'
    Assert ((Get-Content -LiteralPath $prefsFile -Raw) -notmatch '浇花') '倒计时事项不应保存到设置'
    $atLogin=[SunFrog.Companion]::new($prefsRoot,$null)
    $atLogin.ConfigureStartup($readLogin,$writeLogin,$true)
    $atLogin.Show()
    try {
        Assert (!$atLogin.Content.Children[0].IsVisible -and !$atLogin.ShowActivated -and !$atLogin.Topmost) '登录启动未收起或丢失置顶偏好'
    } finally { $atLogin.Close() }
    Write-Output 'PASS: 模拟自启开关、登录收起、置顶、提示音与喝水和起身间隔保存'
    Click $tabs.Children[0]
    $stage = [SunFrog.Stage]::new([SunFrog.Run]::new($a,$names),[SunFrog.Run]::PondBackground())
    $stage.Show()
    Pump 180
    Assert ($stage.IsVisible -and $stage.ActualWidth -gt 250 -and $stage.Title -eq '奶油蛙 · 整理中') '整理动画窗口未打开'
    $bar = $stage.Content.Children[1].Child
    Assert ($bar.Children[0].Text -match '^已吃') '整理进度文案异常'
    Click $bar.Children[1]
    Click $bar.Children[2]
    Assert ($stage.Content.Children[0].Paused -and $stage.Content.Children[0].Speed -eq 2) '控制栏暂停或调速失败'
    Click $bar.Children[3]
    Assert (!$stage.IsVisible -and !$stage.Completed) '取消被当成完成'
    $stage = [SunFrog.Stage]::new([SunFrog.Run]::new($a,$names),[SunFrog.Run]::PondBackground())
    $stage.Content.Children[0].Speed = 80
    $stage.Show()
    Pump 1800
    Assert (!$stage.IsVisible -and $stage.Completed) '完整动画未触发完成'
    Assert (@(Get-ChildItem -LiteralPath $temp -File).Count -eq 1) '测试动画修改了备份'
} finally { $pet.Close() }
Write-Output 'PASS: 整理面板入口、动画调速、取消及完成'

# 可选预览只导出虚构数据。帧由正式界面的绘制代码生成。
if ($Frames) {
    New-Item -ItemType Directory -Path $Frames | Out-Null
    $width = 960; $height = 560
    $sample = New-FrogTestLayout $width $height
    $game = [SunFrog.Run]::new($sample,$sample.Sorted($false))
    $view = [SunFrog.Stage]::new($game,[SunFrog.Run]::PondBackground())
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
