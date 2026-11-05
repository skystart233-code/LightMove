param(
    [string]$Destination,
    [string]$ManifestPath,
    [switch]$ForceDownload,
    [switch]$NoDownload
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'vc-redist-common.ps1')
$repo = Split-Path $PSScriptRoot -Parent
if (!$ManifestPath) { $ManifestPath = Join-Path $repo 'packaging\vc-redist.json' }
$manifest = Get-Content -LiteralPath $ManifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
if (!$Destination) { $Destination = Join-Path $repo 'artifacts\prerequisites\VC_redist.x64.exe' }
$Destination = [IO.Path]::GetFullPath($Destination)

if ((Test-Path -LiteralPath $Destination) -and !$ForceDownload) {
    try {
        Assert-VcRedistFile -Path $Destination -Manifest $manifest
        return (Resolve-Path -LiteralPath $Destination).Path
    } catch {
        Write-Warning "已有 Microsoft 运行库未通过固定校验，将尝试重新获取：$($_.Exception.Message)"
    }
}

if ($NoDownload) { throw '缺少通过固定校验的 Microsoft 运行库，且已禁用下载。' }
$parent = Split-Path $Destination -Parent
New-Item -ItemType Directory -Path $parent -Force | Out-Null
$temporary = $Destination + '.download'
if (Test-Path -LiteralPath $temporary) { Remove-Item -LiteralPath $temporary -Force }
Invoke-WebRequest -Uri $manifest.url -OutFile $temporary -UseBasicParsing
Assert-VcRedistFile -Path $temporary -Manifest $manifest
Move-Item -LiteralPath $temporary -Destination $Destination -Force
return (Resolve-Path -LiteralPath $Destination).Path
