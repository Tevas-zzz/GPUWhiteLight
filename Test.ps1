$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$testOutput = Join-Path (Get-Location) 'work\ProtocolTests.exe'
New-Item -ItemType Directory -Force -Path (Split-Path -Parent $testOutput) | Out-Null
$references = @('/r:System.dll', '/r:System.Core.dll', '/r:System.Drawing.dll', '/r:System.Windows.Forms.dll', '/r:System.Web.Extensions.dll', '/r:System.Xml.dll', '/r:System.IO.Compression.dll', '/r:System.IO.Compression.FileSystem.dll')
& $compiler /nologo /target:exe /platform:x64 /main:ProtocolTests "/out:$testOutput" $references "$PSScriptRoot\GpuProtocol.cs" "$PSScriptRoot\GPUWhiteLight.cs" "$PSScriptRoot\Native5060.cs" "$PSScriptRoot\LightingColor.cs" "$PSScriptRoot\MainForm.cs" "$PSScriptRoot\ProtocolTests.cs"
if ($LASTEXITCODE -ne 0) { throw 'Test build failed.' }
& $testOutput --render
if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }
