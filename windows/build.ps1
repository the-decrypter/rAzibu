param([string]$OutputDirectory = "dist")
$ErrorActionPreference = "Stop"
$compiler = Join-Path $env:windir "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path -LiteralPath $compiler)) {
    throw "The Windows .NET Framework 4.x compiler was not found."
}
New-Item -ItemType Directory -Force -Path $OutputDirectory | Out-Null
$destination = Join-Path (Resolve-Path -LiteralPath $OutputDirectory).Path "rAzibu-USB-Creator.exe"
$arguments = @(
    "/nologo", "/target:winexe", "/platform:x64", "/optimize+", "/warnaserror+",
    "/out:$destination", "/reference:System.dll", "/reference:System.Core.dll",
    "/reference:System.Drawing.dll", "/reference:System.Windows.Forms.dll",
    "/reference:System.Management.dll", (Join-Path $PSScriptRoot "DiskWriter.cs"),
    (Join-Path $PSScriptRoot "Program.cs")
)
& $compiler @arguments
if ($LASTEXITCODE -ne 0) {
    throw "USB Creator compilation failed with exit code $LASTEXITCODE."
}
Write-Output $destination
