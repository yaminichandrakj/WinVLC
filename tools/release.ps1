# Builds WinVLC and its installer into the release folder. Files from the last release, if present there, make a smaller update.
param([Parameter(Mandatory)][string]$Version, [string]$Notes, [string]$Output = "$PSScriptRoot\..\release", [string]$Dotnet = 'dotnet', [string]$Vpk = 'vpk')
$ErrorActionPreference = 'Stop'
$root = Resolve-Path "$PSScriptRoot\.."
$app = Join-Path $Output 'app'
if (Test-Path $app) { Remove-Item $app -Recurse -Force }
New-Item -ItemType Directory -Force $app | Out-Null
$env:PATH += ";${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer"
& $Dotnet publish "$root\src\WinVLC.App\WinVLC.App.csproj" -c Release -p:Platform=x64 "-p:Version=$Version" -v quiet -o $app
if ($LASTEXITCODE) { throw 'The build failed.' }
Remove-Item "$app\libvlc\win-x64\*.lib" -ErrorAction SilentlyContinue
Copy-Item "$root\LICENSE", "$root\THIRD-PARTY.md" $app
$options = @('pack', '--packId', 'yaminichandrakj.WinVLC', '--packTitle', 'WinVLC', '--packAuthors', 'Yaminichandra K J', '--packVersion', $Version, '--packDir', $app,
    '--mainExe', 'WinVLC.exe', '--icon', "$root\src\WinVLC.App\Assets\WinVLC.ico", '--shortcuts', 'StartMenuRoot', '--outputDir', "$Output\files")
if ($Notes) { $options += '--releaseNotes', $Notes }
& $Vpk @options
if ($LASTEXITCODE) { throw 'The installer could not be made.' }
Move-Item "$Output\files\yaminichandrakj.WinVLC-win-Setup.exe" "$Output\files\WinVLC-$Version-Setup.exe" -Force
