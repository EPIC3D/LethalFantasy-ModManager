# Builds the Mod Menu and puts it where the manager embeds it. Run it only when src\ModMenu changed (and raise its version):
# the manager compares installed copies with exactly this file.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
dotnet build "$root\src\ModMenu" -c Release -v q -nologo "-p:PathMap=$root=."
if ($LASTEXITCODE) { throw 'build failed' }
Copy-Item "$root\src\ModMenu\bin\Release\netstandard2.1\LFModMenu.dll" "$root\src\LFModManager\LFModMenu.dll"
"SHA-256 $((Get-FileHash "$root\src\LFModManager\LFModMenu.dll").Hash.ToLower())"
