[CmdletBinding()]
param(
    [string] $RepositoryRoot = (Split-Path $PSScriptRoot -Parent),
    [switch] $PassThru
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath($RepositoryRoot).TrimEnd([IO.Path]::DirectorySeparatorChar)
$docs = Join-Path $root 'docs'
$problems = [Collections.Generic.List[string]]::new()
$warnings = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
$anchorCache = @{}
$linkCount = 0
$compatibility = @{
    'api-error-contract.md' = 'integration/api-error-contract.md'
    'audit-read-api-contract.md' = 'integration/audit/audit-read-api-contract.md'
    'audit-read-api-evidence.md' = 'evidence/audit/audit-read-api-evidence.md'
    'stage-2-entry-gate-and-decisions.md' = 'implementation/decisions/stage-2-entry-gate-and-decisions.md'
    'stage-2-traceability-checklist.md' = 'implementation/traceability/stage-2-traceability-checklist.md'
}

function Get-Prose([string] $Text) {
    $result = [Text.StringBuilder]::new()
    $fenceCharacter = ''
    $fenceLength = 0
    foreach ($line in ($Text -split '\r?\n')) {
        $fence = [regex]::Match($line, '^ {0,3}(`{3,}|~{3,})(.*)$')
        if ($fence.Success) {
            $token = $fence.Groups[1].Value
            if ($fenceLength -eq 0) {
                $fenceCharacter = $token.Substring(0, 1)
                $fenceLength = $token.Length
            }
            elseif ($token.StartsWith($fenceCharacter) -and $token.Length -ge $fenceLength -and [string]::IsNullOrWhiteSpace($fence.Groups[2].Value)) {
                $fenceLength = 0
            }
            [void] $result.AppendLine()
        }
        elseif ($fenceLength -eq 0) {
            [void] $result.AppendLine($line)
        }
        else {
            [void] $result.AppendLine()
        }
    }
    return $result.ToString()
}

function Get-Anchors([string] $Path) {
    if ($anchorCache.ContainsKey($Path)) { return ,$anchorCache[$Path] }
    $anchors = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $content = Get-Prose ([IO.File]::ReadAllText($Path))
    foreach ($match in [regex]::Matches($content, '(?m)^(?: {0,3}#{1,6}[^\S\r\n]+(?<atx>[^\r\n]+?)[^\S\r\n]*#*[^\S\r\n]*\r?$| {0,3}(?<setext>\S[^\r\n]*)\r?\n {0,3}(?:=+|-+)[^\S\r\n]*\r?$)')) {
        $title = if ($match.Groups['atx'].Success) { $match.Groups['atx'].Value } else { $match.Groups['setext'].Value }
        $title = [regex]::Replace($title, '!?\[([^\]]+)\]\([^)]*\)', '$1')
        $title = [regex]::Replace($title, '<[^>]*>', '')
        $title = [Net.WebUtility]::HtmlDecode($title).ToLowerInvariant()
        $slug = [regex]::Replace($title, '[^\p{L}\p{N}\p{M}_\-\s]', '') -replace '\s', '-'
        $candidate = $slug
        $suffix = 0
        while ($anchors.Contains($candidate)) {
            $suffix++
            $candidate = "$slug-$suffix"
        }
        [void] $anchors.Add($candidate)
    }
    foreach ($match in [regex]::Matches($content, '<[A-Za-z][^>]*\b(?:id|name)\s*=\s*["'']([^"'']+)["''][^>]*>')) {
        [void] $anchors.Add($match.Groups[1].Value)
    }
    $anchorCache[$Path] = $anchors
    return ,$anchors
}

function Get-Links([string] $Text, [string] $Label) {
    $prose = Get-Prose $Text
    # Inline code is a captured example, not an active Markdown link.
    $prose = [regex]::Replace($prose, '(`+)[^\r\n]*?\1', '')
    $references = @{}
    foreach ($match in [regex]::Matches($prose, '(?m)^ {0,3}\[(?<id>[^\]]+)\]:\s*(?:<(?<angle>[^>]+)>|(?<url>\S+))')) {
        $key = [regex]::Replace($match.Groups['id'].Value.Trim(), '\s+', ' ')
        $references[$key] = $(if ($match.Groups['angle'].Success) { $match.Groups['angle'].Value } else { $match.Groups['url'].Value })
    }
    $links = [Collections.Generic.List[string]]::new()
    foreach ($match in [regex]::Matches($prose, '!?\[[^\]\r\n]*\]\(\s*(?:<(?<angle>[^>]+)>|(?<url>(?:\\.|[^\s)])+))\s*(?:["''][^\r\n]*?["'']\s*)?\)')) {
        $links.Add($(if ($match.Groups['angle'].Success) { $match.Groups['angle'].Value } else { $match.Groups['url'].Value }))
    }
    foreach ($match in [regex]::Matches($prose, '!?\[(?<label>[^\]\r\n]+)\]\[(?<id>[^\]\r\n]*)\]')) {
        $key = $match.Groups['id'].Value
        if ($key.Length -eq 0) { $key = $match.Groups['label'].Value }
        $key = [regex]::Replace($key.Trim(), '\s+', ' ')
        if ($references.ContainsKey($key)) { $links.Add($references[$key]) }
        else { $problems.Add("${Label}: undefined reference [$key]") }
    }
    # Shortcut references are links only when a matching definition exists.
    foreach ($match in [regex]::Matches($prose, '(?<![!\w\]])\[(?<id>[^\]\r\n]+)\](?![(:\[])')) {
        $key = [regex]::Replace($match.Groups['id'].Value.Trim(), '\s+', ' ')
        if ($references.ContainsKey($key)) { $links.Add($references[$key]) }
    }
    return $links.ToArray()
}

function Test-Within([string] $Path, [string] $Directory) {
    return $Path.Equals($Directory, [StringComparison]::OrdinalIgnoreCase) -or
        $Path.StartsWith($Directory + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)
}

function Resolve-LocalLink([string] $Source, [string] $Url) {
    if ($Url -match '^(?:[a-zA-Z][a-zA-Z0-9+.-]*:|//)') {
        if ($Url -match '^file:') { $problems.Add("${Source}: use relative paths instead of file URLs") }
        return $null
    }
    $parts = $Url -split '#', 2
    $pathPart = [Uri]::UnescapeDataString(($parts[0] -split '\?', 2)[0]) -replace '\\([ ()])', '$1'
    if ([IO.Path]::IsPathRooted($pathPart)) {
        $problems.Add("${Source}: absolute local link is not portable: $Url")
        return $null
    }
    $target = if ($pathPart.Length -eq 0) { $Source } else { [IO.Path]::GetFullPath((Join-Path (Split-Path $Source -Parent) $pathPart)) }
    if (-not (Test-Within $target $root)) {
        $allowedSibling = $false
        foreach ($siblingName in @('BHMS_Frontend', 'BHMS_Specifications')) {
            $sibling = Join-Path (Split-Path $root -Parent) $siblingName
            if (Test-Within $target $sibling) {
                $allowedSibling = $true
                if (-not (Test-Path -LiteralPath $sibling -PathType Container)) {
                    [void] $warnings.Add("Sibling checkout unavailable: $siblingName; external targets not verified")
                    return $null
                }
            }
        }
        if (-not $allowedSibling) {
            $problems.Add("${Source}: local link escapes the permitted repositories: $Url")
            return $null
        }
    }
    if (-not (Test-Path -LiteralPath $target)) {
        $problems.Add("${Source}: missing target: $Url")
        return $null
    }
    if ($parts.Count -gt 1 -and $parts[1].Length -gt 0 -and [IO.Path]::GetExtension($target) -eq '.md') {
        $anchor = [Uri]::UnescapeDataString($parts[1])
        if (-not (Get-Anchors $target).Contains($anchor)) { $problems.Add("${Source}: missing anchor: $Url") }
    }
    return $target
}

# Files git ignores (local review output, coverage) are never published, so they are not checked.
$ignored = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
try {
    $gitIgnored = @(git -C $root ls-files --others --ignored --exclude-standard -- docs 2>$null)
    if ($LASTEXITCODE -eq 0) { foreach ($path in $gitIgnored) { [void] $ignored.Add([IO.Path]::GetFullPath((Join-Path $root $path))) } }
}
catch { }

if (-not (Test-Path -LiteralPath $docs -PathType Container)) {
    $problems.Add('Required docs directory is missing')
    $pages = @()
}
else { $pages = @(Get-ChildItem -LiteralPath $docs -Recurse -File -Filter '*.md' | Where-Object { -not $ignored.Contains($_.FullName) }) }

$indexTargets = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
$indexPath = Join-Path $docs 'README.md'
$files = [Collections.Generic.List[string]]::new()
foreach ($required in @('README.md', 'AGENTS.md', 'docs/README.md', 'docs/documentation-standard.md')) {
    $requiredPath = Join-Path $root $required
    if (-not (Test-Path -LiteralPath $requiredPath -PathType Leaf)) { $problems.Add("Required file missing: $required") }
}
foreach ($page in $pages) { $files.Add($page.FullName) }
foreach ($name in @('README.md', 'AGENTS.md')) {
    $path = Join-Path $root $name
    if (Test-Path -LiteralPath $path -PathType Leaf) { $files.Add($path) }
}
foreach ($file in $files) {
    $text = [IO.File]::ReadAllText($file)
    $relative = [IO.Path]::GetRelativePath($root, $file).Replace('\', '/')
    $isDoc = Test-Within $file $docs
    $fields = @{}
    if ($isDoc) {
        if ([IO.Path]::GetFileName($file) -cne 'README.md' -and [IO.Path]::GetFileName($file) -cnotmatch '^[a-z0-9]+(?:[.-][a-z0-9]+)*\.md$') {
            $problems.Add("${relative}: expected a lowercase kebab-case filename")
        }
        $prose = Get-Prose $text
        if (@([regex]::Matches($prose, '(?m)^#\s+')).Count -ne 1) { $problems.Add("${relative}: expected exactly one H1") }
        foreach ($field in @('Type', 'Status', 'Owner', 'Authority', 'Last reviewed')) {
            $match = [regex]::Match($prose, '(?m)^\|\s*' + [regex]::Escape($field) + '\s*\|\s*(.+?)\s*\|\s*$')
            if (-not $match.Success -or [string]::IsNullOrWhiteSpace($match.Groups[1].Value)) { $problems.Add("${relative}: missing metadata $field") }
            else { $fields[$field] = $match.Groups[1].Value }
        }
        if ($fields.ContainsKey('Type') -and $fields.Type -notin @('guide', 'contract', 'runbook', 'plan', 'decision', 'evidence', 'historical', 'index', 'redirect', 'template')) {
            $problems.Add("${relative}: invalid document type $($fields.Type)")
        }
        if ($fields.ContainsKey('Status') -and $fields.Status -notin @('current', 'draft', 'active', 'accepted', 'complete', 'historical', 'superseded', 'compatibility', 'template')) {
            $problems.Add("${relative}: invalid status $($fields.Status)")
        }
        if ($fields['Status'] -in @('current', 'active', 'accepted') -and $fields.ContainsKey('Last reviewed')) {
            $date = [datetime]::MinValue
            $review = [regex]::Match($fields['Last reviewed'], '^\d{4}-\d{2}-\d{2}')
            if (-not $review.Success -or -not [datetime]::TryParseExact($review.Value, 'yyyy-MM-dd', [Globalization.CultureInfo]::InvariantCulture, [Globalization.DateTimeStyles]::None, [ref] $date)) {
                $problems.Add("${relative}: current/active/accepted documents require an ISO last-review date")
            }
        }
    }
    $links = @(Get-Links $text $relative)
    $localTargets = [Collections.Generic.List[string]]::new()
    foreach ($link in $links) {
        $target = Resolve-LocalLink $file $link
        if ($null -ne $target) {
            $linkCount++
            $localTargets.Add($target)
            if ($file -eq $indexPath) { [void] $indexTargets.Add($target) }
            if ($fields['Status'] -in @('current', 'active', 'accepted') -and $file -ne $indexPath -and (Split-Path $target -Parent) -eq $docs -and $compatibility.ContainsKey([IO.Path]::GetFileName($target))) {
                $problems.Add("${relative}: maintained navigation must use the canonical destination: $link")
            }
        }
    }
    if ($fields['Type'] -eq 'redirect') {
        $leaf = [IO.Path]::GetFileName($file)
        if ((Split-Path $file -Parent) -ne $docs -or -not $compatibility.ContainsKey($leaf)) { $problems.Add("${relative}: unexpected compatibility page") }
        elseif ($fields['Status'] -ne 'compatibility' -or $localTargets.Count -ne 1 -or $localTargets[0] -ne (Join-Path $docs $compatibility[$leaf])) {
            $problems.Add("${relative}: expected exactly one link to its canonical compatibility target")
        }
    }
    if (-not $isDoc -or $fields['Status'] -in @('current', 'active', 'accepted', 'draft')) {
        $prose = Get-Prose $text
        foreach ($match in [regex]::Matches($prose, '(?<![\w/])docs/([a-z0-9][a-z0-9.-]*\.md)')) {
            if ($match.Groups[1].Value -notin @('README.md', 'documentation-standard.md')) {
                $problems.Add("${relative}: unexpected legacy root path: $($match.Value)")
            }
        }
    }
}
foreach ($artifact in @(Get-ChildItem -LiteralPath $docs -Recurse -File -ErrorAction SilentlyContinue)) {
    if ($artifact.FullName -ne $indexPath -and -not $ignored.Contains($artifact.FullName) -and -not $indexTargets.Contains($artifact.FullName)) {
        $problems.Add("docs/README.md: unindexed document/artifact: $([IO.Path]::GetRelativePath($docs, $artifact.FullName))")
    }
}

$result = [pscustomobject]@{ Success = ($problems.Count -eq 0); Documents = $pages.Count; LocalLinks = $linkCount; Errors = $problems.ToArray(); Warnings = @($warnings | Sort-Object) }
if ($PassThru) { return $result }
foreach ($warning in $result.Warnings) { Write-Warning $warning }
foreach ($problem in $result.Errors) { Write-Host "ERROR: $problem" -ForegroundColor Red }
Write-Host "Documentation: $($result.Documents) pages, $($result.LocalLinks) local targets, $($result.Errors.Count) errors, $($result.Warnings.Count) warnings."
if (-not $result.Success) { exit 1 }
