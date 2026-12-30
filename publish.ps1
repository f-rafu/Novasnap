# 配布用の zip を作る。出力は publish\（zip 2 つと SHA256SUMS.txt）
#   Novasnap-<版>-win-x64.zip        .NET を同梱（そのまま動く）
#   Novasnap-<版>-win-x64-lite.zip   .NET 8 Desktop Runtime が必要（小さい）
#   update.json / update.json.sig    アプリが更新を確かめる署名付きの一覧（-NoSign で省く。手順は docs/release.md）
param([switch]$NoSign)
$ErrorActionPreference = 'Stop'

$root = $PSScriptRoot
$project = Join-Path $root 'App\Novasnap.csproj'
$tfm = 'net8.0-windows10.0.19041.0'
$xml = [xml](Get-Content $project -Raw -Encoding UTF8)
$version = "$($xml.Project.PropertyGroup.Version)".Trim()
$out = Join-Path $root 'publish'
$utf8 = New-Object System.Text.UTF8Encoding($true)

# 配る文章はメモ帳で読めるように BOM と CRLF にそろえる
function Copy-Text($from, $to) {
    $text = [IO.File]::ReadAllText($from) -replace "`r?`n", "`r`n"
    [IO.File]::WriteAllText($to, $text, $utf8)
}

# 署名の鍵が無い版を配ると、その版は後から署名付きの更新を受け取れない
if (-not $NoSign -and -not (Get-Content (Join-Path $root 'Core\update-keys.txt') | Where-Object { $_.Trim() -and -not $_.StartsWith('#') })) {
    throw '先に鍵を作る: dotnet run --project Tools/Signer -- keygen（手元で試すだけなら -NoSign）'
}

New-Item -ItemType Directory -Force $out | Out-Null
# 前の版の署名を残さない
foreach ($old in 'update.json', 'update.json.sig') {
    $path = Join-Path $out $old
    if (Test-Path $path) { Remove-Item $path -Force }
}
$zips = @()

foreach ($lite in $false, $true) {
    $name = "Novasnap-$version-win-x64"
    if ($lite) { $name += '-lite' }
    $stage = Join-Path $out "stage\$name"
    $app = Join-Path $stage 'Novasnap'

    # 前の形の中間ファイルや、デバッグ情報（開発機のパス）付きの出力を使い回さない
    foreach ($dir in "App\bin\Release\$tfm\win-x64", "App\obj\Release\$tfm\win-x64", 'Core\bin\Release', 'Core\obj\Release', "publish\stage\$name") {
        $path = Join-Path $root $dir
        if (Test-Path $path) { Remove-Item $path -Recurse -Force }
    }

    $options = @(
        '-c', 'Release', '-r', 'win-x64', '--self-contained', "$(-not $lite)".ToLower(),
        '-p:PublishSingleFile=true', '-p:IncludeNativeLibrariesForSelfExtract=true',
        '-p:DebugType=none', '-p:DebugSymbols=false', "-p:Flavor=$(if ($lite) { 'lite' } else { 'full' })",
        '-o', $app, '-nologo', '-v', 'minimal')
    if (-not $lite) { $options += '-p:EnableCompressionInSingleFile=true' }
    dotnet publish $project @options
    if ($LASTEXITCODE -ne 0) { throw "publish に失敗: $name" }

    foreach ($readme in Get-ChildItem (Join-Path $root 'release') -Filter 'README*.txt') {
        Copy-Text $readme.FullName (Join-Path $app $readme.Name)
    }
    Copy-Text (Join-Path $root 'LICENSE') (Join-Path $app 'LICENSE.txt')
    Copy-Text (Join-Path $root 'release\THIRD-PARTY-NOTICES.txt') (Join-Path $app 'THIRD-PARTY-NOTICES.txt')

    if (-not $lite) {
        # 同梱した .NET のライセンス（使った版の実行時パックから）
        $config = Get-Content (Join-Path $root "App\bin\Release\$tfm\win-x64\Novasnap.runtimeconfig.json") -Raw | ConvertFrom-Json
        $packages = $env:NUGET_PACKAGES
        if (-not $packages) { $packages = Join-Path $env:USERPROFILE '.nuget\packages' }
        $licenses = New-Item -ItemType Directory -Force (Join-Path $app 'licenses')
        foreach ($framework in $config.runtimeOptions.includedFrameworks) {
            $pack = Join-Path $packages "$($framework.name.ToLower()).runtime.win-x64\$($framework.version)"
            $files = @(Get-ChildItem $pack -File | Where-Object { $_.Name -match '^(LICENSE|THIRD-?PARTY-?NOTICES)' })
            if ($files.Count -eq 0) { throw "ライセンスが見つからない: $pack" }
            foreach ($file in $files) {
                Copy-Item $file.FullName (Join-Path $licenses "$($framework.name)-$($file.BaseName).txt")
            }
        }
    }

    # Compress-Archive は区切りが \ になることがあるので、Windows の tar で固める
    $zip = Join-Path $out "$name.zip"
    if (Test-Path $zip) { Remove-Item $zip -Force }
    & "$env:SystemRoot\System32\tar.exe" -a -cf $zip -C $stage Novasnap
    if ($LASTEXITCODE -ne 0) { throw "zip に失敗: $name" }
    $zips += $zip
}

$sums = $zips | ForEach-Object { "$((Get-FileHash $_ -Algorithm SHA256).Hash.ToLower())  $(Split-Path $_ -Leaf)" }
[IO.File]::WriteAllText((Join-Path $out 'SHA256SUMS.txt'), (($sums -join "`n") + "`n"))

if (-not $NoSign) {
    dotnet run --project (Join-Path $root 'Tools\Signer') -c Release -- sign $out $version
    if ($LASTEXITCODE -ne 0) { throw '署名に失敗' }
}
Get-ChildItem $out -File | Select-Object Name, Length
