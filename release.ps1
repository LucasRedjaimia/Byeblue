# Publishes a new Dump Finder version on GitHub: bumps the version, checks that it builds, commits, tags, pushes,
# then starts the "Release (Windows)" workflow on the tag. The workflow (.github/workflows/release.yml) builds the
# published exe from the tagged source, has it signed when signing is set up, and creates the GitHub release.
# The exe built here is never published. Users get the "new version" card at next launch.
#
# Usage:  .\release.ps1 -Version 6.1.0
#   Release notes are read from release-notes\v<Version>.md (Markdown). If the file does not exist yet,
#   a template is created and the script stops so you can fill it in.
param(
    [Parameter(Mandatory = $true)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version,
    [switch]$Draft
)

$ErrorActionPreference = "Stop"
$root = $PSScriptRoot
Set-Location $root

# Runs git / gh and fails only on their exit code. Windows PowerShell 5.1 turns anything a native program writes
# to stderr (git's "LF will be replaced by CRLF" warnings, git push progress) into an error when the output is
# captured, which stopped a release half-way under $ErrorActionPreference = "Stop".
function Invoke-Native([string]$What, [scriptblock]$Command) {
    $saved = $ErrorActionPreference
    $ErrorActionPreference = "Continue"
    try { & $Command 2>&1 | ForEach-Object { "$_" } }
    finally { $ErrorActionPreference = $saved }
    if ($LASTEXITCODE -ne 0) { throw "$What failed (exit code $LASTEXITCODE)" }
}

$gh = (Get-Command gh -ErrorAction SilentlyContinue).Source
if (-not $gh -and (Test-Path "$env:ProgramFiles\GitHub CLI\gh.exe")) { $gh = "$env:ProgramFiles\GitHub CLI\gh.exe" }
if (-not $gh) { throw "GitHub CLI not found. Install it: winget install GitHub.cli" }
# owner/name of this repository, passed to gh with --repo: without it gh looks git up itself to read the
# remote, and from Windows PowerShell it reports "unable to find git executable in PATH" even when git is
# there, which stopped every release at its last step (6.3.1, 6.4.0, 6.5.0).
$originUrl = (git remote get-url origin 2>$null | Select-Object -First 1)
if ($originUrl -notmatch 'github\.com[:/](?<slug>[^/]+/[^/]+?)(\.git)?/?$') { throw "Could not read the GitHub repository from the origin remote ($originUrl)" }
$repoSlug = $Matches['slug']
try { Invoke-Native "gh auth status" { & $gh auth status } | Out-Null }
catch { throw "GitHub CLI is not signed in. Run: gh auth login" }
# The workflow refuses a tag that is not on main: stop before creating one.
$branch = (git branch --show-current | Select-Object -First 1)
if ($branch -ne "main") { throw "Release from main (current branch: $branch)" }

# 1. Release notes
$notesDir = Join-Path $root "release-notes"
$notes = Join-Path $notesDir "v$Version.md"
if (-not (Test-Path $notes)) {
    New-Item -ItemType Directory -Force $notesDir | Out-Null
    $template = "## What's new`n- `n`n## Fixes`n- `n"
    [IO.File]::WriteAllText($notes, $template, (New-Object Text.UTF8Encoding($false)))
    Write-Output "Release notes template created: $notes"
    Write-Output "Fill it in (what is new / what is fixed), then run this script again."
    exit 1
}

# 2. The version must be newer than every existing Windows tag (v*; the Mac app has its own mac-v* tags)
$current = [version]$Version
$tags = git tag --list "v*" | ForEach-Object { try { [version]($_.TrimStart('v')) } catch { $null } } | Where-Object { $_ }
$latest = $tags | Sort-Object -Descending | Select-Object -First 1
if ($latest -and $current -le $latest) { throw "Version $Version is not newer than the latest tag v$latest" }

# 3. Bump the version in the sources (UTF-8, no BOM, like the files themselves)
$utf8 = New-Object Text.UTF8Encoding($false)
function Set-InFile([string]$path, [string]$pattern, [string]$replacement) {
    $full = Join-Path $root $path
    $text = [IO.File]::ReadAllText($full, $utf8)
    $new = [regex]::Replace($text, $pattern, $replacement)
    if ($new -eq $text -and -not ($text -match [regex]::Escape($replacement))) { throw "Version pattern not found in $path" }
    [IO.File]::WriteAllText($full, $new, $utf8)
}
Set-InFile "src\Program.cs" 'AssemblyVersion\("[\d\.]+"\)' "AssemblyVersion(""$Version.0"")"
Set-InFile "src\Program.cs" 'AssemblyFileVersion\("[\d\.]+"\)' "AssemblyFileVersion(""$Version.0"")"
Set-InFile "src\Core\McpServer.cs" 'ServerVersion = "[\d\.]+"' "ServerVersion = ""$Version"""

# 4. Build (a check before tagging: GitHub builds the published exe)
& (Join-Path $root "build.ps1") -NoZip
if ($LASTEXITCODE -and $LASTEXITCODE -ne 0) { throw "Build failed" }
$exe = Join-Path $root "DumpFinder.exe"
$built = (Get-Item $exe).VersionInfo.FileVersion
if ($built -ne "$Version.0") { throw "Built exe reports $built, expected $Version.0" }

# 5. Commit, tag, push
Invoke-Native "git add" { git add -A }
Invoke-Native "git commit" { git commit -m "Version $Version" }
Invoke-Native "git tag" { git tag -a "v$Version" -m "Dump Finder $Version" }
Invoke-Native "git push" { git push origin HEAD }
Invoke-Native "git push (tag)" { git push origin "v$Version" }

# 6. Build, sign and publish on GitHub, from the tag. The exe is named after its version (DumpFinder-6.4.1.exe, like
# the Mac zip). With one name for every release, browsers saved updates as "DumpFinder (1).exe", "DumpFinder (2).exe"…
# next to the old DumpFinder.exe, and opening DumpFinder.exe started the old version again. Installed apps take the
# first .exe asset whatever its name, so every version (6.0 and later) still finds it.
$draftValue = if ($Draft) { "true" } else { "false" }
Invoke-Native "gh workflow run" { & $gh workflow run release.yml --repo $repoSlug --ref "v$Version" -f "draft=$draftValue" }

Write-Output ""
Write-Output "Tag v$Version pushed. GitHub is now building and publishing Dump Finder ${Version}:"
Write-Output "https://github.com/$repoSlug/actions/workflows/release.yml"
Write-Output "The release is public once that run is green. If signing is set up, approve the request on SignPath first."
Write-Output "If the run failed, start it again from that page (Run workflow, tag v$Version): do not run this script again."
