# Builds the ready-to-use package: dist\OpusDive-<version>-win-x64.zip. It needs no .NET on the other PC.
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$version = ([xml](Get-Content src\opusdive.csproj)).Project.PropertyGroup.Version
$out = 'dist\OpusDive'
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
dotnet publish src\opusdive.csproj -c Release -r win-x64 --self-contained -o $out -v q --nologo -p:DebugType=none "-p:PathMap=$PSScriptRoot=/_"
if ($LASTEXITCODE) { throw 'publish failed' }
& "$out\opusdive.exe" make-quiet
if ($LASTEXITCODE) { throw 'opusdivew.exe was not made' }
Get-ChildItem $out -Filter *.pdb | Remove-Item
# only Windows x64 can use this package
Get-ChildItem "$out\runtimes" -Directory -Recurse | Where-Object Name -match "^(win-(arm64|x86)|linux-.*|macos-.*)$" | Remove-Item -Recurse -Force
Copy-Item README.md, README.it.md, LICENSE $out
Copy-Item licenses $out -Recurse # of the parts in the package
$zip = "dist\OpusDive-$version-win-x64.zip"
if (Test-Path $zip) { Remove-Item $zip }
Compress-Archive -Path $out -DestinationPath $zip
"{0}  {1:0} MB  SHA-256 {2}" -f $zip, ((Get-Item $zip).Length / 1MB), (Get-FileHash $zip).Hash
