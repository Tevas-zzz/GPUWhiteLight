$ErrorActionPreference = 'Stop'
$packageRoot = Join-Path $PSScriptRoot "dist"
New-Item -Type Directory -Path $packageRoot -Force | Out-Null
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { throw '.NET Framework 4.x C# compiler was not found.' }
$references = @('/r:System.dll', '/r:System.Core.dll', '/r:System.Drawing.dll', '/r:System.Windows.Forms.dll', '/r:System.Web.Extensions.dll', '/r:System.Xml.dll', '/r:System.IO.Compression.dll', '/r:System.IO.Compression.FileSystem.dll')
& $compiler /nologo /target:winexe /platform:x64 /optimize+ "/win32manifest:$PSScriptRoot\app.manifest" "/out:$packageRoot\GPUWhiteLight.exe" $references "$PSScriptRoot\GpuProtocol.cs" "$PSScriptRoot\GPUWhiteLight.cs" "$PSScriptRoot\Native5060.cs" "$PSScriptRoot\LightingColor.cs" "$PSScriptRoot\MainForm.cs"
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
Copy-Item -LiteralPath "$PSScriptRoot\GPUWhiteLight.exe.config" -Destination "$packageRoot\GPUWhiteLight.exe.config" -Force
Write-Output "Built $packageRoot\GPUWhiteLight.exe"

