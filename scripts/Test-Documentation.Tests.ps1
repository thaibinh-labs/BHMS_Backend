[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$validator = Join-Path $PSScriptRoot 'Test-Documentation.ps1'
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$scratch = Join-Path $tempRoot ('bhms-documentation-tests-' + [Guid]::NewGuid().ToString('N'))
$created = $false
$caseCount = 0

function Write-FixtureFile([string] $Path, [string] $Body) {
    [void] [IO.Directory]::CreateDirectory((Split-Path $Path -Parent))
    [IO.File]::WriteAllText($Path, $Body.Replace("`r`n", "`n") + "`n", [Text.UTF8Encoding]::new($false))
}

function New-Page([string] $Title, [string] $Body, [string] $Type = 'guide', [string] $Status = 'current') {
    return @"
# $Title

| Metadata | Value |
| --- | --- |
| Type | $Type |
| Status | $Status |
| Owner | Fixture engineering |
| Authority | Fixture source |
| Last reviewed | 2026-10-19 (source only) |

$Body
"@
}

function New-Fixture {
    $path = Join-Path $scratch ([Guid]::NewGuid().ToString('N') + '/BHMS_Backend')
    Write-FixtureFile (Join-Path $path 'README.md') '# Fixture repository'
    Write-FixtureFile (Join-Path $path 'AGENTS.md') '# Fixture instructions'
    Write-FixtureFile (Join-Path $path 'docs/README.md') (New-Page 'Index' "[Standard](documentation-standard.md)`n[Guide](development/guide.md)" 'index')
    Write-FixtureFile (Join-Path $path 'docs/documentation-standard.md') (New-Page 'Standard' 'Fixture conventions')
    Write-FixtureFile (Join-Path $path 'docs/development/guide.md') (New-Page 'Guide' "## Repeated`n`n## Repeated`n`n## Địa chỉ`n`n<a id=`"explicit`"></a>")
    return $path
}

function Test-Case([string] $Name, [string] $Path, [bool] $ExpectedSuccess, [string] $ExpectedDiagnostic = '') {
    $before = @{}
    foreach ($file in Get-ChildItem -LiteralPath $Path -Recurse -File) { $before[$file.FullName] = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash }
    $result = & $validator -RepositoryRoot $Path -PassThru
    if ($result.Success -ne $ExpectedSuccess) { throw "${Name}: expected success=$ExpectedSuccess; errors=$($result.Errors -join '; ')" }
    if ($ExpectedDiagnostic -and (($result.Errors + $result.Warnings) -join '; ') -notlike "*$ExpectedDiagnostic*") {
        throw "${Name}: expected diagnostic '$ExpectedDiagnostic'; got $($result.Errors -join '; ') / $($result.Warnings -join '; ')"
    }
    $after = @(Get-ChildItem -LiteralPath $Path -Recurse -File)
    if ($after.Count -ne $before.Count) { throw "${Name}: validator changed the fixture file inventory" }
    foreach ($file in $after) {
        if (-not $before.ContainsKey($file.FullName) -or $before[$file.FullName] -ne (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash) {
            throw "${Name}: validator mutated $($file.FullName)"
        }
    }
    $script:caseCount++
    Write-Host "PASS: $Name"
}

try {
    [void] [IO.Directory]::CreateDirectory($scratch)
    $created = $true

    $fixture = New-Fixture
    Add-Content -LiteralPath (Join-Path $fixture 'README.md') -Value '[duplicate](docs/development/guide.md#repeated-1) [Unicode](docs/development/guide.md#%C4%91%E1%BB%8Ba-ch%E1%BB%89) [explicit](docs/development/guide.md#explicit)'
    Test-Case 'local, duplicate-heading, Unicode and explicit anchors' $fixture $true

    $fixture = New-Fixture
    Add-Content -LiteralPath (Join-Path $fixture 'README.md') -Value '[missing](docs/missing.md)'
    Test-Case 'missing local file fails' $fixture $false 'missing target'

    $fixture = New-Fixture
    Add-Content -LiteralPath (Join-Path $fixture 'README.md') -Value '[missing](docs/development/guide.md#not-a-heading)'
    Test-Case 'missing local anchor fails' $fixture $false 'missing anchor'

    $fixture = New-Fixture
    Add-Content -LiteralPath (Join-Path $fixture 'README.md') -Value @'
~~~markdown
[not active](missing.md)
```
[still fenced](missing.md)
~~~
`[inline example](missing.md)`
[remote](https://example.invalid/unchecked)
'@
    Test-Case 'fenced examples, inline examples and remote URLs are ignored' $fixture $true

    $fixture = New-Fixture
    Add-Content -LiteralPath (Join-Path $fixture 'README.md') -Value @'
[full][target]
[collapsed][]
[shortcut]
[target]: docs/development/guide.md#repeated
[collapsed]: <docs/development/guide.md#repeated-1> "Title"
[shortcut]: docs/development/guide.md#explicit
'@
    Test-Case 'full, collapsed and shortcut reference links resolve' $fixture $true

    $fixture = New-Fixture
    Add-Content -LiteralPath (Join-Path $fixture 'README.md') -Value '[label][undefined]'
    Test-Case 'undefined reference fails' $fixture $false 'undefined reference'

    $fixture = New-Fixture
    Add-Content -LiteralPath (Join-Path $fixture 'README.md') -Value '[label][missing]'
    Add-Content -LiteralPath (Join-Path $fixture 'README.md') -Value '[missing]: docs/absent.md'
    Test-Case 'missing reference target fails' $fixture $false 'missing target'

    $fixture = New-Fixture
    Add-Content -LiteralPath (Join-Path $fixture 'README.md') -Value '![image](assets/missing.png)'
    Test-Case 'missing image fails' $fixture $false 'missing target'

    $fixture = New-Fixture
    Write-FixtureFile (Join-Path $fixture 'assets/image with spaces.svg') '<svg></svg>'
    Add-Content -LiteralPath (Join-Path $fixture 'README.md') -Value '![image](<assets/image with spaces.svg>)'
    Test-Case 'angle-delimited image path with spaces resolves' $fixture $true

    $fixture = New-Fixture
    Write-FixtureFile (Join-Path $fixture 'docs/development/guide.md') '# Missing metadata'
    Test-Case 'missing metadata fails' $fixture $false 'missing metadata'

    $fixture = New-Fixture
    Write-FixtureFile (Join-Path $fixture 'docs/development/guide.md') (New-Page 'Guide' 'Text' 'guide' 'invented')
    Test-Case 'unsupported status fails' $fixture $false 'invalid status'

    $fixture = New-Fixture
    Write-FixtureFile (Join-Path $fixture 'docs/unindexed.md') (New-Page 'Unindexed' 'Text')
    Test-Case 'unindexed document fails' $fixture $false 'unindexed document'

    $fixture = New-Fixture
    Write-FixtureFile (Join-Path $fixture '.gitignore') 'docs/local/'
    Write-FixtureFile (Join-Path $fixture 'docs/local/coverage.xml') '<coverage />'
    Write-FixtureFile (Join-Path $fixture 'docs/local/notes.md') '[broken](missing.md)'
    git -C $fixture init --quiet
    Test-Case 'git-ignored files are not checked' $fixture $true

    $fixture = New-Fixture
    Write-FixtureFile (Join-Path $fixture 'docs/api-error-contract.md') (New-Page 'Moved' '[target](integration/api-error-contract.md)' 'redirect' 'compatibility')
    Add-Content -LiteralPath (Join-Path $fixture 'docs/README.md') -Value '[Legacy](api-error-contract.md)'
    Test-Case 'broken forwarding target fails' $fixture $false 'missing target'

    Write-FixtureFile (Join-Path $fixture 'docs/integration/api-error-contract.md') (New-Page 'Errors' 'Canonical contract' 'contract')
    Add-Content -LiteralPath (Join-Path $fixture 'docs/README.md') -Value '[Contract](integration/api-error-contract.md)'
    Test-Case 'single-hop compatibility page resolves' $fixture $true
    Add-Content -LiteralPath (Join-Path $fixture 'docs/development/guide.md') -Value '[legacy](../api-error-contract.md)'
    Test-Case 'maintained navigation cannot use forwarding pages' $fixture $false 'canonical destination'

    $fixture = New-Fixture
    Add-Content -LiteralPath (Join-Path $fixture 'docs/development/guide.md') -Value 'Read `docs/coding-standard.md`.'
    Test-Case 'legacy plain-text path in current prose fails' $fixture $false 'unexpected legacy root path'

    $fixture = New-Fixture
    Add-Content -LiteralPath (Join-Path $fixture 'README.md') -Value '[Specification](../BHMS_Specifications/decision.md#accepted)'
    Test-Case 'absent sibling checkout warns without failing standalone checkout' $fixture $true 'Sibling checkout unavailable'
    $sibling = Join-Path (Split-Path $fixture -Parent) 'BHMS_Specifications'
    [void] [IO.Directory]::CreateDirectory($sibling)
    Test-Case 'missing target in available sibling fails' $fixture $false 'missing target'
    Write-FixtureFile (Join-Path $sibling 'decision.md') "# Decision`n`n## Accepted"
    Test-Case 'available sibling file and anchor resolve' $fixture $true
    Write-FixtureFile (Join-Path $sibling 'decision.md') '# No accepted heading'
    Test-Case 'missing sibling anchor fails' $fixture $false 'missing anchor'

    $fixture = New-Fixture
    Add-Content -LiteralPath (Join-Path $fixture 'README.md') -Value '[escape](../../unapproved/file.md)'
    Test-Case 'unapproved repository escape fails' $fixture $false 'escapes the permitted repositories'

    $fixture = New-Fixture
    Write-FixtureFile (Join-Path $fixture 'docs/WrongName.md') (New-Page 'Wrong name' 'Text')
    Add-Content -LiteralPath (Join-Path $fixture 'docs/README.md') -Value '[Wrong](WrongName.md)'
    Test-Case 'nonconforming filename fails' $fixture $false 'kebab-case'

    $fixture = New-Fixture
    Add-Content -LiteralPath (Join-Path $fixture 'docs/development/guide.md') -Value "Setext heading`n---"
    Add-Content -LiteralPath (Join-Path $fixture 'README.md') -Value '[setext](docs/development/guide.md#setext-heading)'
    Test-Case 'setext heading anchors resolve' $fixture $true

    $fixture = New-Fixture
    $page = New-Page 'Guide' 'Text'
    Write-FixtureFile (Join-Path $fixture 'docs/development/guide.md') ($page.Replace('2026-10-19', '2026-02-30'))
    Test-Case 'invalid current review date fails' $fixture $false 'ISO last-review date'

    $fixture = New-Fixture
    Write-FixtureFile (Join-Path $fixture 'docs/moved.md') (New-Page 'Moved' '[target](development/guide.md)' 'redirect' 'compatibility')
    Add-Content -LiteralPath (Join-Path $fixture 'docs/README.md') -Value '[Unapproved redirect](moved.md)'
    Test-Case 'unapproved compatibility page fails' $fixture $false 'unexpected compatibility page'

    Write-Host "Documentation validator fixtures: $caseCount passed. Every case also verified read-only behavior."
}
finally {
    # Only remove the verified, uniquely created temporary fixture directory.
    $resolvedScratch = [IO.Path]::GetFullPath($scratch)
    $resolvedTemp = [IO.Path]::GetFullPath($tempRoot).TrimEnd([IO.Path]::DirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
    if ($created -and $resolvedScratch.StartsWith($resolvedTemp, [StringComparison]::OrdinalIgnoreCase) -and [IO.Path]::GetFileName($resolvedScratch) -match '^bhms-documentation-tests-[a-f0-9]{32}$') {
        Remove-Item -LiteralPath $resolvedScratch -Recurse -Force
    }
}
