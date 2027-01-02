param(
    [string]$OutputDirectory=(Join-Path (Split-Path $PSScriptRoot -Parent) 'dist'),
    [ValidatePattern('^\d{8}-\d{6}$')][string]$BuildStamp,
    [string]$NsisPath
)
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$root=Split-Path $PSScriptRoot -Parent
Import-Module (Join-Path $PSScriptRoot 'ReleaseSupport.psm1') -Force
$meta=Import-PowerShellDataFile (Join-Path $root 'project.psd1')
if($meta.AppId -ne 'MilkFrog' -or $meta.Name -ne '奶油蛙' -or $meta.Version -notmatch '^\d+\.\d+\.\d+$'){throw '奶油蛙身份或版本号错误。'}
if(!$BuildStamp){$BuildStamp=[TimeZoneInfo]::ConvertTimeBySystemTimeZoneId([datetime]::UtcNow,'Taipei Standard Time').ToString('yyyyMMdd-HHmmss')}
$name='奶油蛙-安装包-{0}-{1}' -f $meta.Version,$BuildStamp
$outputRoot=[IO.Path]::GetFullPath($OutputDirectory)
$installer=Join-Path $outputRoot ($name+'.exe')
$manifestPath=Join-Path $outputRoot ($name+'.manifest.json')
$checksum=Join-Path $outputRoot ($name+'.sha256')
foreach($file in $installer,$manifestPath,$checksum){
    if(Test-Path -LiteralPath $file){throw "目标已存在，不覆盖：$file"}
}
$work=Join-Path $root ('build/frog-'+$BuildStamp+'-'+[guid]::NewGuid().ToString('N').Substring(0,8))
$payload=Join-Path $work 'payload'
New-Item -ItemType Directory -Path $payload | Out-Null
New-Item -ItemType Directory -Path $outputRoot -Force | Out-Null
$icon=Join-Path $work '奶油蛙.ico'
& (Join-Path $PSScriptRoot 'frog-icon.ps1') -Destination $icon

# 直接编译 WPF 应用，安装目录只包含小蛙程序、卸载程序和编译器许可。
$app=Join-Path $payload '奶油蛙.exe'
$compiler=Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
if(!(Test-Path -LiteralPath $compiler)){$compiler=Join-Path $env:WINDIR 'Microsoft.NET/Framework/v4.0.30319/csc.exe'}
$versionSource=Join-Path $work 'Version.g.cs'
[IO.File]::WriteAllText($versionSource,('[assembly:System.Reflection.AssemblyVersion("{0}.0")][assembly:System.Reflection.AssemblyFileVersion("{0}.0")]' -f $meta.Version))
$sources=@(Get-FrogSourceFiles | Where-Object {$_ -like 'modules/*.cs'} | ForEach-Object {Join-Path $root $_})
$compilerArgs=@('/nologo','/optimize+','/target:winexe','/platform:anycpu','/main:SunFrog.FrogApp',
    "/win32icon:$icon","/out:$app",('/lib:'+(Join-Path (Split-Path $compiler -Parent) 'WPF')),
    '/reference:System.dll,System.Core.dll,System.Drawing.dll,System.Windows.Forms.dll,System.Runtime.Serialization.dll,System.Xml.dll',
    '/reference:WindowsBase.dll,PresentationCore.dll,PresentationFramework.dll,System.Xaml.dll',$versionSource)+$sources
$log=@(& $compiler @compilerArgs 2>&1)
if($LASTEXITCODE -ne 0 -or !(Test-Path -LiteralPath $app)){throw ('奶油蛙编译失败：'+($log -join ' '))}
if(!$NsisPath){$NsisPath=& (Join-Path $PSScriptRoot 'bootstrap-nsis.ps1')}
$version=(@(& $NsisPath /VERSION) -join '').Trim()
if($LASTEXITCODE -ne 0 -or $version -notmatch '^v3\.11'){throw '需要 NSIS 3.11。'}
$license=@('COPYING','COPYING.txt','LICENSE.txt' | ForEach-Object {Join-Path (Split-Path $NsisPath -Parent) $_} | Where-Object {Test-Path -LiteralPath $_}) | Select-Object -First 1
if(!$license){throw '缺少 NSIS 许可。'}
Copy-Item -LiteralPath $license -Destination (Join-Path $payload 'NSIS-LICENSE.txt')
$arguments=@('/NOCONFIG','/NOCD','/V3',"/DAPP_VERSION=$($meta.Version)","/DOUTPUT_FILE=$installer","/DAPP_ICON=$icon","/DPAYLOAD=$payload",(Join-Path $PSScriptRoot 'frog.nsi'))
$log=@(& $NsisPath @arguments 2>&1)
[IO.File]::WriteAllLines((Join-Path $work 'nsis.log'),[string[]]$log)
if($LASTEXITCODE -ne 0 -or !(Test-Path -LiteralPath $installer)){throw ('奶油蛙安装包编译失败：'+($log -join ' '))}

function Get-FrogDigests([string]$Directory,[string[]]$Files){
    foreach($file in $Files){
        [pscustomobject]@{Path=$file;Sha256=(Get-FileHash -LiteralPath (Join-Path $Directory $file) -Algorithm SHA256).Hash}
    }
}
$hash=(Get-FileHash -LiteralPath $installer -Algorithm SHA256).Hash
[IO.File]::WriteAllText($checksum,($hash+'  '+[IO.Path]::GetFileName($installer)+[Environment]::NewLine),[Text.UTF8Encoding]::new($false))
$manifest=[ordered]@{Version=$meta.Version;AppId=$meta.AppId;Compiler='NSIS 3.11';BuildStamp=$BuildStamp;Signed=$false
    Installer=[IO.Path]::GetFileName($installer);InstallerSha256=$hash
    RuntimeFiles=@(Get-FrogDigests $payload @('奶油蛙.exe','NSIS-LICENSE.txt'))
    SourceFiles=@(Get-FrogDigests $root (Get-FrogSourceFiles))}
[IO.File]::WriteAllText($manifestPath,($manifest | ConvertTo-Json -Depth 6),[Text.UTF8Encoding]::new($true))
Write-Host "奶油蛙安装包已生成：$installer"
return [pscustomobject]@{InstallerPath=$installer;ManifestPath=$manifestPath;ChecksumPath=$checksum;PayloadDirectory=$payload;WorkDirectory=$work;BuildStamp=$BuildStamp;Version=$meta.Version;Sha256=$hash}
