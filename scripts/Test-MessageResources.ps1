#Requires -PSEdition Desktop
[CmdletBinding()]
param([string] $RepositoryRoot)

Set-StrictMode -Version Latest
if (-not $RepositoryRoot) { $RepositoryRoot = Split-Path $PSScriptRoot -Parent }
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms
$files = @(Get-ChildItem (Join-Path $RepositoryRoot 'src') -Recurse -Filter '*Messages.resx')
$total = 0
foreach ($file in $files) {
    $source = [System.Resources.ResXResourceReader]::new($file.FullName)
    $source.UseResXDataNodes = $true
    $nodes = @{}
    try {
        foreach ($entry in $source) { $nodes.Add($entry.Key, $entry.Value) }
    } finally { $source.Close() }
    $buffer = [IO.StringWriter]::new()
    $writer = [System.Resources.ResXResourceWriter]::new($buffer)
    foreach ($node in $nodes.Values) { $writer.AddResource($node) }
    $writer.Generate()
    $serialized = $buffer.ToString()
    $writer.Close()
    $roundtrip = [System.Resources.ResXResourceReader]::new([IO.StringReader]::new($serialized))
    $roundtrip.UseResXDataNodes = $true
    $roundtripCount = 0
    try {
        foreach ($entry in $roundtrip) {
            $before = $nodes[$entry.Key]
            if ($before.Comment -cne $entry.Value.Comment) { throw "Comment changed: $($entry.Key)" }
            $beforeValue = $before.GetValue([type[]]@())
            $afterValue = $entry.Value.GetValue([type[]]@())
            if ([string]::IsNullOrWhiteSpace($afterValue) -or $beforeValue -cne $afterValue) {
                throw "Value changed: $($entry.Key)"
            }
            $roundtripCount++
            $total++
        }
    } finally { $roundtrip.Close() }
    if ($roundtripCount -ne $nodes.Count) { throw "Entry count changed: $($file.Name)" }
}
if ($files.Count -eq 0 -or $total -eq 0) { throw 'No message resources found.' }
Write-Output "RESX source-reader/writer round-trip passed: $total values, $($files.Count) catalogs."
