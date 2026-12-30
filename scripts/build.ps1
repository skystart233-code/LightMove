param(
    [Parameter(Mandatory=$true)][string]$OfficialDirectory,
    [string]$OutputRoot,
    [string]$VcRedistPath,
    [switch]$SkipTests
)
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'vc-redist-common.ps1')
$repo=Split-Path $PSScriptRoot -Parent
if (!$OutputRoot) { $OutputRoot=Join-Path $repo 'artifacts\LightMove-0.6.0' }
$OutputRoot=[IO.Path]::GetFullPath($OutputRoot)
$build=Join-Path $OutputRoot 'app'
$metadata=Get-Content -LiteralPath (Join-Path $repo 'project.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$metadata.version=$metadata.legacyVersion
$manifest=Read-VcRedistManifest -Repo $repo
Assert-VcRedistSource -Repo $repo -Manifest $manifest
if ($VcRedistPath) {
    $VcRedistPath=(Resolve-Path -LiteralPath $VcRedistPath).Path
} else {
    $VcRedistPath=& (Join-Path $PSScriptRoot 'get-vc-redist.ps1')
}
Assert-VcRedistFile -Path $VcRedistPath -Manifest $manifest

New-Item -ItemType Directory -Path $OutputRoot -Force | Out-Null
& (Join-Path $repo 'build-zh-CN.ps1') -OfficialDirectory $OfficialDirectory -OutputDirectory $build
if ($LASTEXITCODE -ne 0) { throw 'Desktop build failed.' }

Copy-Item -LiteralPath $VcRedistPath -Destination (Join-Path $build 'VC_redist.x64.exe') -Force
Copy-Item -LiteralPath (Join-Path $repo 'packaging\vc-redist.json') -Destination (Join-Path $build 'vc-redist.json') -Force
Copy-Item -LiteralPath (Join-Path $repo 'third-party\Microsoft.VCRedist\NOTICE.md') -Destination (Join-Path $build 'Microsoft.VCRedist.NOTICE.md') -Force

if (!$SkipTests) { & (Join-Path $PSScriptRoot 'test.ps1') -BuildDirectory $build }
if ($LASTEXITCODE -ne 0) { throw 'Desktop tests failed.' }

$package=Join-Path $OutputRoot ('LightMove-'+$metadata.version+'-windows-x64.exe')
& (Join-Path $repo 'packaging\build-lightmove.ps1') -AppBuildDirectory $build -OutputFile $package -VcRedistPath $VcRedistPath
if ($LASTEXITCODE -ne 0) { throw 'Single-EXE packaging failed.' }

$file=Get-Item -LiteralPath $package
$hash=(Get-FileHash -LiteralPath $package -Algorithm SHA256).Hash.ToLowerInvariant()
($hash+'  '+$file.Name) | Set-Content -LiteralPath ($package+'.sha256') -Encoding ASCII
[ordered]@{
    product=$metadata.name
    version=$metadata.version
    exe=$file.Name
    bytes=$file.Length
    sha256=$hash
    vcRedist=[ordered]@{
        file=$manifest.fileName
        version=$manifest.version
        bytes=[long]$manifest.size
        sha256=$manifest.sha256
        url=$manifest.url
    }
    upstreamVersion=$metadata.upstreamVersion
    builtUtc=[DateTime]::UtcNow.ToString('O')
} | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $OutputRoot 'build-info.json') -Encoding UTF8

Write-Output ("Built: "+$file.FullName)
Write-Output ("SHA256: "+$hash)
