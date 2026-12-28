# Builds the optional plugin and puts it where the manager embeds it. Run it only when src\SaveGuard changed (and raise its version):
# the manager compares installed copies with exactly this file.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
dotnet build "$root\src\SaveGuard" -c Release -v q -nologo "-p:PathMap=$root=."
if ($LASTEXITCODE) { throw 'build failed' }
Copy-Item "$root\src\SaveGuard\bin\Release\netstandard2.1\LFSaveGuard.dll" "$root\src\LFModManager\LFSaveGuard.dll"
"SHA-256 $((Get-FileHash "$root\src\LFModManager\LFSaveGuard.dll").Hash.ToLower())"
