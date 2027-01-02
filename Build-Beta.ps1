#Requires -Version 7.4
param([Parameter(Mandatory)][string]$Config, [version]$Version = '0.2.0.0')
$ErrorActionPreference = 'Stop'
$configFile = (Resolve-Path $Config).Path
Set-Location $PSScriptRoot
$settings = Get-Content -Raw $configFile | ConvertFrom-Json
if ($settings.Endpoint -notmatch '^https://[\d.]+:\d+/$' -or $settings.Pin -cnotmatch '^[0-9A-F]{64}$' -or
    ($settings.PSObject.Properties.Name | Where-Object { $_ -notin 'Endpoint','Pin' })) { throw 'Invalid beta target' }
$feed = 'artifacts/feed'
if (!(Test-Path "$feed/.git") -or (git -C $feed branch --show-current) -ne 'dalamud') { throw 'Create the dalamud worktree in artifacts/feed first' }
$build = Join-Path $PSScriptRoot "artifacts/build-$([guid]::NewGuid())"
dotnet build src/A_Roleplay_Reborn.csproj --no-restore -c Release -o $build "-p:ArrBetaConfig=$configFile" "-p:Version=$Version"
if ($LASTEXITCODE) { throw 'Build failed' }
$name = 'A_Roleplay_Reborn'
$manifest = Get-Content "$build/$name.json" -Raw | ConvertFrom-Json -AsHashtable
if ($manifest.InternalName -ne $name -or $manifest.AssemblyVersion -ne "$Version" -or !$manifest.DalamudApiLevel) { throw 'Invalid plugin manifest' }
$assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes("$build/$name.dll"))
$reader = [IO.StreamReader]::new($assembly.GetManifestResourceStream('arr.beta.json'))
$embedded = $reader.ReadToEnd() | ConvertFrom-Json
$reader.Dispose()
if ($embedded.Endpoint -ne $settings.Endpoint -or $embedded.Pin -ne $settings.Pin) { throw 'Target mismatch' }
$zipName = "$name-$Version.zip"
$zip = Join-Path $PSScriptRoot "$feed/$zipName"
$stage = Join-Path $build 'bundle'
New-Item -ItemType Directory $stage | Out-Null
Copy-Item "$build/*.dll","$build/$name.json","$build/$name.deps.json",'src/lib/NAudio-NOTICE.md','LICENSE' $stage
Copy-Item "$build/Assets" $stage -Recurse
if (!(Test-Path "$stage/Assets/Sounds/notificacion_dados_ascendente_05s.wav")) { throw 'Missing audio' }
$temp = Join-Path $build $zipName
[IO.Compression.ZipFile]::CreateFromDirectory($stage,$temp)
Copy-Item $temp $zip -Force
$base = 'https://raw.githubusercontent.com/Runnestar/A-Roleplay-Reborn/dalamud'
$manifest.DownloadLinkInstall = "$base/$zipName"
$manifest.DownloadLinkUpdate = "$base/$zipName"
$manifest.LastUpdate = [DateTimeOffset]::UtcNow.ToUnixTimeSeconds()
$manifest.DownloadCount = 0
ConvertTo-Json -InputObject @($manifest) -Depth 10 | Set-Content "$feed/repo.json" -Encoding utf8NoBOM
Write-Host "Prepared $base/repo.json"
