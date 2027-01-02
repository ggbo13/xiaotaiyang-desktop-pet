param([string]$ManifestPath)
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$root=Split-Path $PSScriptRoot -Parent
Import-Module (Join-Path $root 'tools/ReleaseSupport.psm1') -Force
$meta=Import-PowerShellDataFile (Join-Path $root 'project.psd1')
if(!$ManifestPath){
    $out=Join-Path ([IO.Path]::GetTempPath()) ('奶油蛙 验收 '+[guid]::NewGuid().ToString('N'))
    $result=& (Join-Path $root 'tools/build-installer.ps1') -OutputDirectory $out
    $ManifestPath=$result.ManifestPath
}
$manifest=Get-Content -LiteralPath $ManifestPath -Raw | ConvertFrom-Json
$installer=Join-Path (Split-Path $ManifestPath -Parent) $manifest.Installer
if($manifest.Installer -ne ('奶油蛙-安装包-'+$meta.Version+'-'+$manifest.BuildStamp+'.exe') -or
    $manifest.AppId -ne 'MilkFrog' -or $manifest.Version -ne $meta.Version){throw '文件名、版本或产品身份不符'}
if($manifest.Signed -ne $false -or (Get-AuthenticodeSignature -LiteralPath $installer).Status -ne 'NotSigned'){throw '预期未签名安装包'}
if((Get-FileHash -LiteralPath $installer).Hash -ne $manifest.InstallerSha256){throw '安装包摘要不匹配'}
if((Get-Content -Raw -LiteralPath $ManifestPath) -match '小太阳|xiaotaiyang|assets/|data/'){throw '清单包含其他产品或用户数据'}
if($manifest.RuntimeFiles.Count -ne 2 -or $manifest.RuntimeFiles.Path -notcontains '奶油蛙.exe' -or
    $manifest.RuntimeFiles.Path -notcontains 'NSIS-LICENSE.txt'){throw '程序载荷不独立'}
$work=Get-ChildItem -LiteralPath (Join-Path $root 'build') -Directory -Filter ('frog-'+$manifest.BuildStamp+'-*') |
    Where-Object {Test-Path -LiteralPath (Join-Path $_.FullName 'nsis.log')} | Select-Object -First 1
$payload=Join-Path $work.FullName 'payload'
$exe=Join-Path $payload '奶油蛙.exe'
if(@(Get-ChildItem -LiteralPath $payload -Force -Recurse).Count -ne 2){throw '包含清单外文件'}
foreach($item in $manifest.RuntimeFiles){
    if((Get-FileHash -LiteralPath (Join-Path $payload $item.Path)).Hash -ne $item.Sha256){throw '程序文件校验失败'}
}
$script=Get-Content -LiteralPath (Join-Path $root 'tools/frog.nsi') -Raw
if($script -match '小太阳|xiaotaiyang|--frog|RMDir\s+/r'){throw '安装脚本仍含旧入口或递归卸载'}
foreach($entry in '$DESKTOP\奶油蛙.lnk','$SMPROGRAMS\奶油蛙.lnk'){
    if(!$script.Contains(('CreateShortcut "{0}" "$INSTDIR\奶油蛙.exe" "" "$INSTDIR\奶油蛙.exe" 0' -f $entry))){throw "快捷方式或图标错误：$entry"}
}
if(!$script.Contains('"DisplayName" "奶油蛙"') -or !$script.Contains('Exec ''"$INSTDIR\奶油蛙.exe"''') -or
    !$script.Contains('"$INSTDIR\奶油蛙.exe" --at-login')){throw '安装完成启动、登录或应用列表配置错误'}
Write-Output 'PASS: 独立安装包、安装入口、桌面与开始菜单、自动启动、程序清单'

# 逐帧检查独立程序及安装器的资源，防止只改文件名而仍显示旧图标。
$icon=[IO.File]::ReadAllBytes((Join-Path $work.FullName '奶油蛙.ico'))
$encoding=[Text.Encoding]::GetEncoding(28591)
$widths=16,20,24,32,40,48,64,96,128,256
if([BitConverter]::ToUInt16($icon,4) -ne $widths.Count){throw '图标缺少必要尺寸'}
foreach($path in $exe,$installer){
    $info=(Get-Item -LiteralPath $path).VersionInfo
    if($info.ProductName -ne '奶油蛙' -or $info.FileDescription -notlike '奶油蛙*'){throw '程序属性中的产品名称不正确'}
    $binary=$encoding.GetString([IO.File]::ReadAllBytes($path))
    foreach($old in '小太阳','XiaoTaiYang'){
        if($binary.Contains($encoding.GetString([Text.Encoding]::Unicode.GetBytes($old))) -or $binary.Contains($old)){throw '程序包含其他产品标识'}
    }
    for($i=0;$i -lt $widths.Count;$i++){
        $base=6+16*$i
        $size=[BitConverter]::ToInt32($icon,($base+8))
        $start=[BitConverter]::ToInt32($icon,($base+12))
        if($icon[$base] -ne $widths[$i]%256 -or !$binary.Contains($encoding.GetString($icon,$start,$size))){throw "嵌入的图标不匹配：$path 尺寸 $($widths[$i])"}
    }
}
Write-Output 'PASS: 应用与安装程序均内嵌奶油蛙的 10 种图标尺寸'
$probe=Start-Process -FilePath $exe -ArgumentList '--verify' -WindowStyle Hidden -PassThru -Wait
if($probe.ExitCode -ne 0){throw "独立程序窗口初始化失败 $($probe.ExitCode)"}
$refused=$false
try{$null=& (Join-Path $root 'tools/build-installer.ps1') -OutputDirectory (Split-Path $installer -Parent) -BuildStamp $manifest.BuildStamp}
catch{$refused=$_.Exception.Message -like '*不覆盖*'}
if(!$refused){throw '未拦截同名安装包'}
Write-Output "PASS: 独立程序可加载，已有包受保护。$installer"
$releaseDir=Join-Path $work.FullName ('assets-check-'+[guid]::NewGuid().ToString('N'))
$upload=@(New-FrogReleaseAssets -ManifestPath $ManifestPath -Destination $releaseDir)
$name=[IO.Path]::GetFileName($upload[0])
$summary=Get-Content -LiteralPath $upload[2] -Raw | ConvertFrom-Json
if($name -ne $manifest.Installer.Replace('奶油蛙-安装包-','NaiYouWa-Setup-') -or $summary.Installer -ne $name -or
    $summary.InstallerSha256 -ne (Get-FileHash -LiteralPath $upload[0]).Hash -or
    [IO.File]::ReadAllText($upload[1]).Trim() -ne ($manifest.InstallerSha256+'  '+$name)){throw 'GitHub 下载文件与校验文件不一致'}
Write-Output 'PASS: 中文安装包与下载版字节一致，下载版名称和两份校验文件匹配'
