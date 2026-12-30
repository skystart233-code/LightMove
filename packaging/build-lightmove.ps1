param(
    [Parameter(Mandatory=$true)][string]$AppBuildDirectory,
    [Parameter(Mandatory=$true)][string]$OutputFile,
    [string]$VcRedistPath,
    [switch]$RustPreview
)
$ErrorActionPreference='Stop'
. (Join-Path (Split-Path $PSScriptRoot -Parent) 'scripts\vc-redist-common.ps1')
$repo=Split-Path $PSScriptRoot -Parent
$app=(Resolve-Path -LiteralPath $AppBuildDirectory).Path
$output=[IO.Path]::GetFullPath($OutputFile)
$metadata=Get-Content -LiteralPath (Join-Path $repo 'project.json') -Raw -Encoding UTF8 | ConvertFrom-Json
if (!$RustPreview) { $metadata.version=$metadata.legacyVersion }
$manifest=Read-VcRedistManifest -Repo $repo
Assert-VcRedistSource -Repo $repo -Manifest $manifest
if (!$VcRedistPath) { $VcRedistPath=Join-Path $app $manifest.fileName }
$VcRedistPath=(Resolve-Path -LiteralPath $VcRedistPath).Path
Assert-VcRedistFile -Path $VcRedistPath -Manifest $manifest
New-Item -ItemType Directory -Path (Split-Path $output -Parent) -Force | Out-Null

$stage=Join-Path $repo ('artifacts\lightmove-package\'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path (Join-Path $stage 'driver') -Force | Out-Null
New-Item -ItemType Directory -Path (Join-Path $stage 'third-party\ShakeToFindCursor') -Force | Out-Null
New-Item -ItemType Directory -Path (Join-Path $stage 'third-party\Newtonsoft.Json') -Force | Out-Null
New-Item -ItemType Directory -Path (Join-Path $stage 'third-party\Microsoft.VCRedist') -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $app 'rawaccel.exe') -Destination (Join-Path $stage 'LightMove.exe')
Copy-Item -LiteralPath (Join-Path $app 'LightMove.CursorGuard.exe') -Destination (Join-Path $stage 'LightMove.CursorGuard.exe')
Copy-Item -LiteralPath (Join-Path $app 'rawaccel.exe.config') -Destination (Join-Path $stage 'LightMove.exe.config')
foreach($name in @('wrapper.dll','Newtonsoft.Json.dll','writer.exe','installer.exe','uninstaller.exe','LICENSE')) {
    Copy-Item -LiteralPath (Join-Path $app $name) -Destination (Join-Path $stage $name)
}
if ($RustPreview) { Copy-Item -LiteralPath (Join-Path $app 'lightmove_core.dll') -Destination (Join-Path $stage 'lightmove_core.dll') }
Copy-Item -LiteralPath (Join-Path $app 'driver\rawaccel.sys') -Destination (Join-Path $stage 'driver\rawaccel.sys')
Copy-Item -LiteralPath $VcRedistPath -Destination (Join-Path $stage $manifest.fileName)
Copy-Item -LiteralPath (Join-Path $repo 'packaging\vc-redist.json') -Destination (Join-Path $stage 'vc-redist.json')
Copy-Item -LiteralPath (Join-Path $repo 'README.zh-CN.md') -Destination (Join-Path $stage '使用说明.md')
Copy-Item -LiteralPath (Join-Path $repo 'LICENSE') -Destination (Join-Path $stage 'LICENSE')
Copy-Item -LiteralPath (Join-Path $repo 'third-party\ShakeToFindCursor\LICENSE') -Destination (Join-Path $stage 'third-party\ShakeToFindCursor\LICENSE')
Copy-Item -LiteralPath (Join-Path $repo 'third-party\ShakeToFindCursor\NOTICE.md') -Destination (Join-Path $stage 'third-party\ShakeToFindCursor\NOTICE.md')
Copy-Item -LiteralPath (Join-Path $repo 'third-party\Newtonsoft.Json\LICENSE.md') -Destination (Join-Path $stage 'third-party\Newtonsoft.Json\LICENSE.md')
Copy-Item -LiteralPath (Join-Path $repo 'third-party\Newtonsoft.Json\NOTICE.md') -Destination (Join-Path $stage 'third-party\Newtonsoft.Json\NOTICE.md')
Copy-Item -LiteralPath (Join-Path $repo 'third-party\Microsoft.VCRedist\NOTICE.md') -Destination (Join-Path $stage 'third-party\Microsoft.VCRedist\NOTICE.md')
Copy-Item -LiteralPath (Join-Path $repo 'THIRD_PARTY_NOTICES.md') -Destination (Join-Path $stage 'THIRD_PARTY_NOTICES.md')

$thirdParty=Get-Content -Raw -Encoding UTF8 -LiteralPath (Join-Path $repo 'THIRD_PARTY_NOTICES.md')
$shakeNotice=Get-Content -Raw -Encoding UTF8 -LiteralPath (Join-Path $repo 'third-party\ShakeToFindCursor\NOTICE.md')
$rawLicense=Get-Content -Raw -Encoding UTF8 -LiteralPath (Join-Path $repo 'LICENSE')
$shakeLicense=Get-Content -Raw -Encoding UTF8 -LiteralPath (Join-Path $repo 'third-party\ShakeToFindCursor\LICENSE')
$newtonLicense=Get-Content -Raw -Encoding UTF8 -LiteralPath (Join-Path $repo 'third-party\Newtonsoft.Json\LICENSE.md')
$microsoftNotice=Get-Content -Raw -Encoding UTF8 -LiteralPath (Join-Path $repo 'third-party\Microsoft.VCRedist\NOTICE.md')
$sections=@(
    $thirdParty,
    ("# ShakeToFindCursor 来源与改动`r`n`r`n"+$shakeNotice),
    ("# Raw Accel / LightMove MIT License`r`n`r`n"+$rawLicense),
    ("# ShakeToFindCursor MIT License`r`n`r`n"+$shakeLicense),
    ("# Newtonsoft.Json 13.0.1 MIT License`r`n`r`n"+$newtonLicense),
    ("# Microsoft Visual C++ 2015-2022 Redistributable (x64) - Microsoft 许可，非 MIT`r`n`r`n"+$microsoftNotice)
)
($sections -join "`r`n`r`n---`r`n`r`n") | Set-Content -LiteralPath (Join-Path $stage '开源组件许可.txt') -Encoding UTF8
$installDir=if($RustPreview) { 'LightMove-Rust' } else { 'LightMove' }
@"
轻移 LightMove · $($metadata.version) 社区预览版
独立维护仓库：https://github.com/skystart233-code/LightMove
基于 RawAccelOfficial/rawaccel v1.7.1，使用官方原版驱动和封装库。

单文件包含：轻移程序、官方鼠标驱动、Microsoft Visual C++ 2015-2022 Redistributable (x64)。
Microsoft 组件版本：$($manifest.version)
Microsoft 组件 SHA-256：$($manifest.sha256)
Microsoft 组件大小：$($manifest.size) 字节
Microsoft 组件来源：$($manifest.url)
Microsoft 组件按其自身许可使用，不是 MIT；许可链接：$($manifest.licenseUrl)
安装时保留 Microsoft 原版界面、许可与 Windows 管理员授权提示。

首次运行会在当前用户的 LocalAppData\Programs\$installDir 解包所需文件。
如果缺少运行环境，引导页会先安装随附的 Microsoft VC++ 运行库，再引导安装官方鼠标驱动。
软件不会自动重启；只有用户在引导页明确确认后才会重启。
适用于 Windows 10/11 x64，需要 .NET Framework 4.7.2+。
缺少 .NET Framework 4.7.2 的系统不能仅靠本 EXE 离线运行。
"@ | Set-Content -LiteralPath (Join-Path $stage '版本与来源.txt') -Encoding UTF8

$payload=Join-Path (Split-Path $stage -Parent) ([IO.Path]::GetFileName($stage)+'.zip')
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $payload
$refs=Join-Path ${env:ProgramFiles(x86)} 'Reference Assemblies\Microsoft\Framework\.NETFramework\v4.7.2'
$arguments=@('/nologo','/nostdlib+','/target:winexe','/platform:x64','/langversion:7.3','/codepage:65001','/optimize+',
    ('/out:"'+$output+'"'),
    ('/win32manifest:"'+(Join-Path $repo 'grapher\app.manifest')+'"'),
    ('/win32icon:"'+(Join-Path $repo 'grapher\lightmove.ico')+'"'),
    ('/resource:"'+$payload+'",LightMove.Payload.zip'))
foreach($name in @('mscorlib','System','System.Core','System.Windows.Forms','System.Drawing','System.IO.Compression','System.IO.Compression.FileSystem','System.Runtime.Serialization','System.Xml','System.Management','System.ServiceProcess')) {
    $arguments += '/reference:"'+(Join-Path $refs ($name+'.dll'))+'"'
}
if ($RustPreview) { $arguments += '/define:LIGHTMOVE_RUST' }
$sourceFiles=@(
    (Join-Path $PSScriptRoot 'LightMoveLauncher.cs'),
    (Join-Path $repo 'grapher\CurveEditing\LightTheme.cs'),
    (Join-Path $repo 'grapher\CurveEditing\ModernWindow.cs'),
    (Join-Path $repo 'grapher\CurveEditing\WindowChrome.cs'),
    (Join-Path $repo 'grapher\CurveEditing\SetupPanel.cs'),
    (Join-Path $repo 'grapher\CurveEditing\LightMoveSetupForm.cs')
)
$sourceFiles += @(Get-ChildItem -LiteralPath (Join-Path $repo 'grapher\Setup') -Filter '*.cs' | ForEach-Object { $_.FullName })
foreach($file in $sourceFiles) { $arguments += '"'+$file+'"' }
$response=Join-Path $stage 'launcher.rsp'
$arguments | Set-Content -LiteralPath $response -Encoding UTF8
$sdk=@(& dotnet --list-sdks)[-1]
if($sdk -notmatch '^(\S+) \[(.+)\]') { throw '.NET SDK required.' }
$compiler=Join-Path $Matches[2] ($Matches[1]+'\Roslyn\bincore\csc.dll')
& dotnet $compiler /noconfig ('@'+$response)
if($LASTEXITCODE -ne 0) { throw 'Launcher compilation failed.' }
Get-Item -LiteralPath $output | Select-Object FullName,Length
