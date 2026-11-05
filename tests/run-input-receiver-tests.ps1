param([Parameter(Mandatory=$true)][string]$BuildDirectory)
$ErrorActionPreference='Stop'
$repo=Split-Path $PSScriptRoot -Parent
$build=(Resolve-Path -LiteralPath $BuildDirectory).Path
$qa=Join-Path $repo ('artifacts\input-tests\'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $qa -Force | Out-Null
foreach($name in @('wrapper.dll','Newtonsoft.Json.dll')) { Copy-Item -LiteralPath (Join-Path $build $name) -Destination $qa }
$rsp=Get-Content -LiteralPath (Join-Path $repo 'artifacts\zh-CN-build\compile.rsp') -Raw
$form=Join-Path $repo 'grapher\Form1.cs'
$manager=Join-Path $repo 'grapher\Models\Serialized\SettingsManager.cs'
$designer=Join-Path $repo 'grapher\Form1.Designer.cs'
$formCopy=Join-Path $qa 'Form1.cs'
$managerCopy=Join-Path $qa 'SettingsManager.cs'
$designerCopy=Join-Path $qa 'Form1.Designer.cs'
(Get-Content -LiteralPath $form -Raw).Replace('VersionHelper.ValidOrThrow()', 'new Version(1,7,1)') | Set-Content -LiteralPath $formCopy -Encoding UTF8
(Get-Content -LiteralPath $manager -Raw).Replace('DriverConfig.GetActive()', 'DriverConfig.GetDefault()').Replace('ActiveConfig.Activate()', 'System.Diagnostics.Debug.Fail("Driver activation prohibited during QA")').Replace('DriverConfig.Deactivate()', 'System.Diagnostics.Debug.Fail("Driver reset prohibited during QA")') | Set-Content -LiteralPath $managerCopy -Encoding UTF8
[regex]::Replace((Get-Content -LiteralPath $designer -Raw), '(?m)^.*this\.(FormClosing|Shown) \+=.*\r?\n', '') | Set-Content -LiteralPath $designerCopy -Encoding UTF8
$themes=Join-Path $repo 'grapher\Models\Theming\IO\ThemeFileOperations.cs'
$themesCopy=Join-Path $qa 'ThemeFileOperations.cs'
$themesText=Get-Content -LiteralPath $themes -Raw
$startMarker='public IEnumerable<ColorScheme> LoadThemes()'
$endMarker='private void CreateDefaultThemes()'
if([regex]::Matches($themesText,[regex]::Escape($startMarker)).Count -ne 1 -or [regex]::Matches($themesText,[regex]::Escape($endMarker)).Count -ne 1) { throw 'ThemeFileOperations LoadThemes anchors not unique.' }
$startIndex=$themesText.IndexOf($startMarker)
$endIndex=$themesText.IndexOf($endMarker)
if($startIndex -lt 0 -or $endIndex -le $startIndex) { throw 'ThemeFileOperations LoadThemes anchors missing.' }
$nl=if($themesText.Contains("`r`n")) { "`r`n" } else { "`n" }
$replacement=@(
'public IEnumerable<ColorScheme> LoadThemes()'
'        {'
'            ThemePath = Path.Combine(Environment.CurrentDirectory, "themes");'
''
'            return new[]'
'            {'
'                ColorScheme.LightTheme,'
'                ColorScheme.LightStreamerTheme,'
'                ColorScheme.DarkTheme,'
'                ColorScheme.DarkStreamerTheme,'
'                ColorScheme.AccentedDarkTheme'
'            };'
'        }'
''
'        '
) -join $nl
$themesQa=$themesText.Substring(0,$startIndex)+$replacement+$themesText.Substring($endIndex)
Set-Content -LiteralPath $themesCopy -Value $themesQa -Encoding UTF8 -NoNewline
$themesCheck=Get-Content -LiteralPath $themesCopy -Raw
if(!$themesCheck.Contains('return new[]') -or $themesCheck.Contains('Directory.GetFiles(ThemePath)') -or !$themesCheck.Contains($endMarker)) { throw 'ThemeFileOperations QA copy verification failed.' }
if((Get-Content -LiteralPath $themes -Raw) -ne $themesText) { throw 'ThemeFileOperations product source changed.' }
$rsp=$rsp.Replace($form,$formCopy).Replace($manager,$managerCopy).Replace($designer,$designerCopy).Replace($themes,$themesCopy)
if(!$rsp.Contains($themesCopy) -or $rsp.Contains($themes)) { throw 'ThemeFileOperations QA path replacement failed.' }
$rsp=[regex]::Replace($rsp,'/out:"[^"]+"',('/out:"'+(Join-Path $qa 'InputReceiverTests.exe')+'"'))
$rsp += "`r`n/main:InputReceiverTests`r`n" + '"' + (Join-Path $PSScriptRoot 'InputReceiverTests.cs') + '"'
$response=Join-Path $qa 'compile.rsp'
$rsp | Set-Content -LiteralPath $response -Encoding UTF8
$sdk=@(& dotnet --list-sdks)[-1]
if($sdk -notmatch '^(\S+) \[(.+)\]') { throw '.NET SDK required.' }
& dotnet (Join-Path $Matches[2] ($Matches[1]+'\Roslyn\bincore\csc.dll')) /noconfig ('@'+$response)
if($LASTEXITCODE -ne 0) { throw 'Input test build failed.' }
Copy-Item -LiteralPath (Join-Path $build 'rawaccel.exe.config') -Destination (Join-Path $qa 'InputReceiverTests.exe.config')
$p=Start-Process -FilePath (Join-Path $qa 'InputReceiverTests.exe') -WorkingDirectory $qa -WindowStyle Hidden -PassThru
if(!$p.WaitForExit(30000)) { throw 'Input tests timed out.' }
$result=Get-Content -LiteralPath (Join-Path $qa 'input-receiver-test-result.txt') -Raw
$result
if($p.ExitCode -ne 0 -or !$result.StartsWith('PASS:')) { throw 'Input tests failed.' }
