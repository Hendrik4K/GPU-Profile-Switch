# Builds the Stream Deck plugin with the C# compiler that ships with Windows and runs the tests. Installs nothing.
#   pwsh -NoProfile -File Bauen.ps1   -> build\de.hendrik4k.gpuprofile.streamDeckPlugin
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot; $out = Join-Path $root 'build'; $dir = Join-Path $out 'de.hendrik4k.gpuprofile.sdPlugin'
New-Item -ItemType Directory -Force $dir | Out-Null
$fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$refs = 'System.dll', 'System.Core.dll', 'System.Drawing.dll', 'System.Web.Extensions.dll', 'Microsoft.CSharp.dll' | ForEach-Object { '/reference:' + (Join-Path $fw $_) }
$src = (Get-ChildItem (Join-Path $root 'src') -Filter *.cs).FullName
$test = Join-Path $out 'tests.exe'
& (Join-Path $fw 'csc.exe') /nologo /codepage:65001 /target:exe /main:GpuProfileSwitch.Tests "/out:$test" @refs $src (Join-Path $root 'tests\Tests.cs') (Join-Path $root 'tests\Pictures.cs')
if ($LASTEXITCODE) { throw 'Compiling the tests failed.' }
& $test
if ($LASTEXITCODE) { throw 'Tests failed.' }
$exe = Join-Path $dir 'gpu-profile-switch.exe'
& (Join-Path $fw 'csc.exe') /nologo /codepage:65001 /target:winexe /platform:anycpu /optimize+ "/out:$exe" @refs $src
if ($LASTEXITCODE) { throw 'Compiling failed.' }
Start-Process $exe -ArgumentList '--icons', "`"$(Join-Path $dir 'images')`"" -Wait
Copy-Item (Join-Path $root 'plugin\*') $dir -Recurse -Force
$zip = Join-Path $out 'de.hendrik4k.gpuprofile.streamDeckPlugin'
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$fs = [IO.File]::Create($zip); $z = [IO.Compression.ZipArchive]::new($fs, 'Create')
try {
    Get-ChildItem $dir -Recurse -File | ForEach-Object {
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($z, $_.FullName, ('de.hendrik4k.gpuprofile.sdPlugin/' + $_.FullName.Substring($dir.Length + 1).Replace('\', '/')))
    }
} finally { $z.Dispose(); $fs.Dispose() }
Write-Host "Built: $zip"
