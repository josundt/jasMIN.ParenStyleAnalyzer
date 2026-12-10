# Run with PowerShell 7 from any directory.
$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'jasMIN.ParenStyleAnalyzer.csproj'
$artifacts = Join-Path $PSScriptRoot 'artifacts'

dotnet pack $project -c Release -o $artifacts
if ($LASTEXITCODE -ne 0) {
    throw 'dotnet pack failed.'
}

Add-Type -AssemblyName System.IO.Compression.FileSystem
$assembly = Join-Path $PSScriptRoot 'bin/Release/netstandard2.0/jasMIN.ParenStyleAnalyzer.dll'
$manifest = Join-Path $PSScriptRoot 'source.extension.vsixmanifest'
$extension = Join-Path $artifacts 'jasMIN.ParenStyleAnalyzer.vsix'
$stream = [System.IO.File]::Create($extension)
try {
    $zip = [System.IO.Compression.ZipArchive]::new($stream, 'Create', $true)
    try {
        [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
            $zip, $assembly, 'jasMIN.ParenStyleAnalyzer.dll') | Out-Null
        [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
            $zip, $manifest, 'extension.vsixmanifest') | Out-Null
        $types = $zip.CreateEntry('[Content_Types].xml')
        $writer = [System.IO.StreamWriter]::new($types.Open())
        try {
            $writer.Write(@'
<?xml version="1.0" encoding="utf-8"?>
<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
  <Default Extension="dll" ContentType="application/octet-stream" />
  <Default Extension="vsixmanifest" ContentType="text/xml" />
</Types>
'@)
        } finally {
            $writer.Dispose()
        }
    } finally {
        $zip.Dispose()
    }
} finally {
    $stream.Dispose()
}

Get-ChildItem -LiteralPath $artifacts -File
