# Run with PowerShell 7 from any directory.
$ErrorActionPreference = 'Stop'
$projectDirectory = Join-Path $PSScriptRoot 'jasMIN.ParenStyleAnalyzer'
$project = Join-Path $projectDirectory 'jasMIN.ParenStyleAnalyzer.csproj'
$artifacts = Join-Path $projectDirectory 'artifacts'

dotnet pack $project -c Release -p:BuildVsix=true -o $artifacts
if ($LASTEXITCODE -ne 0) {
    throw 'dotnet pack failed.'
}

$extension = Join-Path $projectDirectory 'bin/Release/netstandard2.0/jasMIN.ParenStyleAnalyzer.vsix'
Copy-Item -LiteralPath $extension -Destination $artifacts
Get-ChildItem -LiteralPath $artifacts -File
