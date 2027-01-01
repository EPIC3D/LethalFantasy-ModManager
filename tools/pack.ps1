# Tests, builds and packs the release zip: dist\LFModManager-<version>.zip (sign it with tools\sign_releases.py)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
dotnet build "$root\tests\LFModManager.Tests" -c Release -v q -nologo
if ($LASTEXITCODE) { throw 'build failed' }
# all tests, in four parts at the same time
$parts = 1..4 | ForEach-Object {
    $env:LFMM_PART = "$_/4"
    $p = Start-Process "$root\tests\LFModManager.Tests\bin\Release\net48\LFModManager.Tests.exe" -PassThru -NoNewWindow
    $null = $p.Handle # else the exit code is lost
    $p
}
$env:LFMM_PART = $null
$parts | Wait-Process
if ($parts | Where-Object { $_.ExitCode -ne 0 }) { throw 'tests failed' }
$exe = "$root\src\LFModManager\bin\Release\net48\LFModManager.exe"
$version = [Reflection.AssemblyName]::GetAssemblyName($exe).Version.ToString(3)
New-Item -ItemType Directory -Force "$root\dist" | Out-Null
$zip = "$root\dist\LFModManager-$version.zip"
if (Test-Path $zip) { throw "$zip exists already: raise the version in LFModManager.csproj or move the old file away" }
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$z = [IO.Compression.ZipFile]::Open($zip, 'Create')
try {
    foreach ($f in @(@($exe, 'LFModManager.exe'), @("$root\README.md", 'README.md'), @("$root\LICENSE", 'LICENSE'), @("$root\licenses\BepInEx-LICENSE.txt", 'BepInEx-LICENSE.txt'))) {
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($z, $f[0], 'ModManager/' + $f[1])
    }
} finally { $z.Dispose() }
"$zip`nSHA-256 $((Get-FileHash $zip).Hash.ToLower())"
