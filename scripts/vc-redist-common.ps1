# Shared checks for the pinned Microsoft VC++ redistributable build input.
# This file never executes the installer.

function Read-VcRedistManifest {
    param([Parameter(Mandatory=$true)][string]$Repo)
    $path = Join-Path $Repo 'packaging\vc-redist.json'
    if (!(Test-Path -LiteralPath $path)) { throw "缺少 Microsoft 运行库清单：$path" }
    $manifest = Get-Content -LiteralPath $path -Raw -Encoding UTF8 | ConvertFrom-Json
    foreach ($name in @('component','version','fileName','size','sha256','url','licenseUrl')) {
        if (!$manifest.$name) { throw "Microsoft 运行库清单缺少字段：$name" }
    }
    if ($manifest.sha256 -notmatch '^[0-9a-fA-F]{64}$') { throw 'Microsoft 运行库清单的 SHA-256 格式无效。' }
    return $manifest
}

function Assert-VcRedistFile {
    param(
        [Parameter(Mandatory=$true)][string]$Path,
        [Parameter(Mandatory=$true)]$Manifest
    )
    if (!(Test-Path -LiteralPath $Path)) { throw "找不到 Microsoft 运行库安装程序：$Path" }
    $item = Get-Item -LiteralPath $Path
    if ($item.Length -ne [long]$Manifest.size) {
        throw "Microsoft 运行库大小不一致：期望 $($Manifest.size)，实际 $($item.Length)。"
    }
    $hash = (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($hash -ne ([string]$Manifest.sha256).ToLowerInvariant()) {
        throw "Microsoft 运行库 SHA-256 不一致：期望 $($Manifest.sha256)，实际 $hash。"
    }
    $signature = Get-AuthenticodeSignature -LiteralPath $Path
    if ("$($signature.Status)" -ne 'Valid') {
        throw "Microsoft 运行库 Authenticode 状态不是 Valid：$($signature.Status)。"
    }
    if (!$signature.SignerCertificate -or $signature.SignerCertificate.Subject -notmatch 'Microsoft Corporation') {
        throw 'Microsoft 运行库签名者不是 Microsoft Corporation。'
    }
    $versionText = $item.VersionInfo.FileVersion
    if ([string]::IsNullOrWhiteSpace($versionText)) { $versionText = $item.VersionInfo.ProductVersion }
    try { $actual = [Version]$versionText } catch { throw "Microsoft 运行库版本无法解析：$versionText" }
    $expected = [Version]$Manifest.version
    if ($actual -ne $expected) {
        throw "Microsoft 运行库版本不一致：期望 $($Manifest.version)，实际 $versionText。"
    }
}

function Assert-VcRedistSource {
    param(
        [Parameter(Mandatory=$true)][string]$Repo,
        [Parameter(Mandatory=$true)]$Manifest
    )
    $sourcePath = Join-Path $Repo 'grapher\Setup\VcRedistInfo.cs'
    if (!(Test-Path -LiteralPath $sourcePath)) { throw "缺少 VcRedistInfo.cs：$sourcePath" }
    $source = Get-Content -LiteralPath $sourcePath -Raw -Encoding UTF8
    if ($source -notmatch [regex]::Escape([string]$Manifest.sha256)) {
        throw 'VcRedistInfo.cs 的 SHA-256 与 packaging/vc-redist.json 不一致。'
    }
    if ($source -notmatch [regex]::Escape([string]$Manifest.version)) {
        throw 'VcRedistInfo.cs 的版本与 packaging/vc-redist.json 不一致。'
    }
    if ($source -notmatch [regex]::Escape([string]$Manifest.url)) {
        throw 'VcRedistInfo.cs 的下载 URL 与 packaging/vc-redist.json 不一致。'
    }
    if ($source -notmatch ('Size\s*=\s*' + [regex]::Escape([string]$Manifest.size))) {
        throw 'VcRedistInfo.cs 的大小与 packaging/vc-redist.json 不一致。'
    }
}
