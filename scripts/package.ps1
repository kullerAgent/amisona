# Builds the release zip (spec 4: one self-contained .exe, no installer):
#   artifacts/Amisona-<version>-win-x64.zip
# It holds one folder, Amisona, with Amisona.exe, START-HERE.txt, README.md, LICENSE.txt, THIRD-PARTY-NOTICES.txt and
# DOTNET-THIRD-PARTY-NOTICES.txt (the .NET runtime's own notices, copied unchanged from the runtime package that is
# built into the exe). The folder is there so that extracting the zip anywhere gives one folder to keep, and later
# one folder to delete.
#
# The script stops with an error, and leaves no zip behind, if:
#   - there are changes that aren't committed (the exe carries the commit's id, so it must match the files);
#   - a file is missing, or publish writes a file the zip doesn't expect;
#   - the exe, the README, START-HERE.txt or the notices name another version or another zip;
#   - the notices don't cover a library or a .NET version that is built into the exe;
#   - the README's download link isn't this zip's, or the zip's README links to a file that isn't in the zip.
# At the end it prints the zip's size and SHA-256 hash for the release notes.
#
# Run: powershell -NoProfile -ExecutionPolicy Bypass -File scripts/package.ps1
# For a trial build with uncommitted changes, add -AllowUncommitted. Never release such a zip.
param([switch]$AllowUncommitted)
$ErrorActionPreference = 'Stop'

# Where releases are published. The README's download link and the links in the zip's README are checked against it.
$repository = 'https://github.com/kullerAgent/amisona'

$root = Split-Path $PSScriptRoot -Parent
$project = Join-Path $root 'src\Amisona.App\Amisona.App.csproj'
$publish = Join-Path $root 'artifacts\publish'
$zipRoot = Join-Path $root 'artifacts\zip'
$stage = Join-Path $zipRoot 'Amisona'
$version = ([xml](Get-Content $project)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
if (-not $version) {
    throw "No <Version> in $project."
}

$tag = "v$version"
$zipName = "Amisona-$version-win-x64.zip"
$zip = Join-Path $root "artifacts\$zipName"

function Assert-File([string]$path) {
    if (-not (Test-Path $path -PathType Leaf)) {
        throw "A file the zip needs is missing: $path"
    }
}

# Git's lines for a command in this repo, or $null when git isn't there or this isn't a repo (a source zip, say).
function Get-GitLines([string[]]$arguments) {
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $lines = & git -C $root @arguments 2>$null
        if ($LASTEXITCODE -ne 0) {
            return $null
        }

        return , @($lines)
    }
    catch {
        return $null
    }
    finally {
        $ErrorActionPreference = $previous
    }
}

# Clear out the last run first, the old zip included, so a run that stops leaves nothing that looks like a result.
foreach ($path in $publish, $zipRoot, $zip) {
    if (Test-Path $path) {
        Remove-Item -Recurse -Force $path
    }
}

$changes = Get-GitLines 'status', '--porcelain'
if ($null -eq $changes) {
    'Note: not a git repository, so uncommitted changes can''t be checked.'
}
elseif ($changes.Count -gt 0) {
    if (-not $AllowUncommitted) {
        throw "There are $($changes.Count) uncommitted changes. Commit them first, so that the zip matches a commit, or pass -AllowUncommitted for a trial build."
    }

    "WARNING: $($changes.Count) uncommitted changes. This zip is a trial build: don't release it."
}

# Not compressed (EnableCompressionInSingleFile): that halves the exe but unpacks it into memory at every start, and
# the tray app would use about twice the memory all day. The zip is about 70 MB either way.
# Run from the repo root, so that global.json picks the SDK wherever the script was started from.
Push-Location $root
try {
    dotnet publish $project -c Release -r win-x64 --self-contained `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -o $publish
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet publish failed with exit code $LASTEXITCODE."
    }
}
finally {
    Pop-Location
}

# The exe: the only file publish may write, and it must carry this version.
$exe = Join-Path $publish 'Amisona.exe'
Assert-File $exe
$extra = @(Get-ChildItem $publish -Recurse -File | Where-Object { $_.FullName -ne $exe })
if ($extra.Count -gt 0) {
    throw "dotnet publish wrote files the zip doesn't expect: $(($extra | ForEach-Object Name) -join ', ')"
}

$exeVersion = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($exe).ProductVersion
if ($exeVersion -ne $version -and -not "$exeVersion".StartsWith("$version+")) {
    throw "Amisona.exe says it is version '$exeVersion', not $version."
}

New-Item -ItemType Directory -Force $stage | Out-Null
Copy-Item $exe $stage
foreach ($name in 'START-HERE.txt', 'LICENSE.txt', 'THIRD-PARTY-NOTICES.txt') {
    Assert-File (Join-Path $root $name)
    Copy-Item (Join-Path $root $name) $stage
}

# What this publish built in: restore records the libraries and the runtime packages in project.assets.json.
$assetsPath = Join-Path $root 'src\Amisona.App\obj\project.assets.json'
Assert-File $assetsPath
$assets = Get-Content $assetsPath -Raw | ConvertFrom-Json
$packageFolders = @($assets.packageFolders.PSObject.Properties.Name)
$downloads = @($assets.project.frameworks.PSObject.Properties.Value | ForEach-Object { $_.downloadDependencies })
function Get-RuntimePackVersion([string]$name) {
    $entry = $downloads | Where-Object { $_.name -eq $name } | Select-Object -First 1
    if (-not $entry -or $entry.version -notmatch '^\[(?<version>[^,\]]+)') {
        throw "project.assets.json doesn't name the runtime package $name."
    }

    $Matches.version.Trim()
}

# The .NET runtime's own notices, unchanged, from the runtime package that was built in.
$runtimeVersion = Get-RuntimePackVersion 'Microsoft.NETCore.App.Runtime.win-x64'
$desktopVersion = Get-RuntimePackVersion 'Microsoft.WindowsDesktop.App.Runtime.win-x64'
$runtimeNotices = $packageFolders |
    ForEach-Object { Join-Path $_ "microsoft.netcore.app.runtime.win-x64\$runtimeVersion\THIRD-PARTY-NOTICES.TXT" } |
    Where-Object { Test-Path $_ -PathType Leaf } | Select-Object -First 1
if (-not $runtimeNotices) {
    throw "Can't find THIRD-PARTY-NOTICES.TXT of Microsoft.NETCore.App.Runtime.win-x64 $runtimeVersion in the NuGet package folders."
}

Copy-Item $runtimeNotices (Join-Path $stage 'DOTNET-THIRD-PARTY-NOTICES.txt')

# THIRD-PARTY-NOTICES.txt must name this version of Amisona, the .NET versions inside the exe (a newer SDK builds
# newer ones in) and every library with its version.
$notices = Get-Content (Join-Path $root 'THIRD-PARTY-NOTICES.txt') -Raw
$update = 'Update THIRD-PARTY-NOTICES.txt, and check that the licence texts it repeats still match that version.'
foreach ($phrase in "Amisona $version.", ".NET Runtime $runtimeVersion", ".NET Windows Desktop Runtime $desktopVersion") {
    if (-not $notices.Contains($phrase)) {
        throw "THIRD-PARTY-NOTICES.txt doesn't say '$phrase', but that is what this build is. $update"
    }
}

# Only packages that put files into the app count: build tools the SDK adds (the IL linker's tasks) ship nothing.
$target = $assets.targets.PSObject.Properties | Where-Object { $_.Name -like '*/win-x64' } | Select-Object -First 1
if (-not $target) {
    throw "project.assets.json has no win-x64 target."
}

foreach ($library in $target.Value.PSObject.Properties) {
    $ships = @('runtime', 'native', 'runtimeTargets' | Where-Object { $library.Value.PSObject.Properties[$_] }).Count -gt 0
    if ($library.Value.type -ne 'package' -or -not $ships) {
        continue
    }

    $name, $libraryVersion = $library.Name -split '/', 2
    # One part of the notices covers each family of packages: all NAudio.* under NAudio, all H.* under H.NotifyIcon.
    $family = if ($name -match '^NAudio(\.|$)') { 'NAudio' } elseif ($name -match '^H\.') { 'H.NotifyIcon' } else { $name }
    $named = [regex]::IsMatch($notices, '(?<![\w.])' + [regex]::Escape($name) + '(?!\.?\w)')
    $headed = [regex]::IsMatch($notices, '(?m)^\d+\. ' + [regex]::Escape("$family $libraryVersion") + '(?![\w.])')
    if (-not $named -or -not $headed) {
        throw "THIRD-PARTY-NOTICES.txt doesn't cover $name $libraryVersion, which is built into Amisona.exe. $update"
    }
}

# The README and START-HERE.txt must be about this version and this zip, wherever they name one.
$readmePath = Join-Path $root 'README.md'
Assert-File $readmePath
$readme = Get-Content $readmePath -Raw -Encoding UTF8
$startHere = Get-Content (Join-Path $root 'START-HERE.txt') -Raw -Encoding UTF8
foreach ($text in @{ Name = 'README.md'; Text = $readme }, @{ Name = 'START-HERE.txt'; Text = $startHere }) {
    foreach ($match in [regex]::Matches($text.Text, 'Amisona-[0-9][^\s/"''`)]*?-win-x64\.zip')) {
        if ($match.Value -ne $zipName) {
            throw "$($text.Name) names '$($match.Value)', but this zip is $zipName."
        }
    }
}

$readmeVersions = @([regex]::Matches($readme, 'Version (?<version>[0-9][0-9A-Za-z.+-]*)') | ForEach-Object { $_.Groups['version'].Value.TrimEnd('.') })
if ($readmeVersions.Count -eq 0 -or @($readmeVersions | Where-Object { $_ -ne $version }).Count -gt 0) {
    throw "README.md must say 'Version $version' wherever it names a version; it says: $($readmeVersions -join ', ')."
}

if ($startHere -notmatch ('(?m)^AMISONA ' + [regex]::Escape($version) + '\r?$')) {
    throw "START-HERE.txt must start with the line 'AMISONA $version'."
}

# The README's download link must be this zip's. In the zip, its pictures and its links to the docs point to the
# published tag, because the zip holds no docs folder.
$downloadLink = "$repository/releases/download/$tag/$zipName"
if (-not $readme.Contains($downloadLink)) {
    throw "README.md doesn't link to this zip. Its download button must point to $downloadLink"
}

if ($readme -match '!\[[^\]]*\]\((?!https://)') {
    throw 'README.md has a Markdown picture with a path in the repo. Use an <img> tag, which this script points to the published tag for the zip.'
}

$raw = $repository -replace '^https://github\.com/', 'https://raw.githubusercontent.com/'
$zipReadme = $readme -replace '(?<attribute>\b(?:src|srcset)=")docs/', "`${attribute}$raw/$tag/docs/"
$zipReadme = $zipReadme -replace '\]\(docs/', "]($repository/blob/$tag/docs/"
[System.IO.File]::WriteAllText((Join-Path $stage 'README.md'), $zipReadme, (New-Object System.Text.UTF8Encoding $false))

# Every link left in the zip's README goes to the web, to a place in the README itself, or to a file in the zip.
$targets = @([regex]::Matches($zipReadme, '\]\((?<target>[^)\s]+)\)') | ForEach-Object { $_.Groups['target'].Value }) +
    @([regex]::Matches($zipReadme, '\b(?:href|src|srcset)="(?<target>[^"]+)"') | ForEach-Object { $_.Groups['target'].Value })
foreach ($target in $targets) {
    if ($target -match '^(https://|#)') {
        continue
    }

    if (-not (Test-Path (Join-Path $stage $target) -PathType Leaf)) {
        throw "The zip's README links to '$target', which isn't in the zip."
    }
}

# START-HERE.txt tells people what the zip holds and what to delete to remove the app: it must name every file.
$expected = 'Amisona.exe', 'DOTNET-THIRD-PARTY-NOTICES.txt', 'LICENSE.txt', 'README.md', 'START-HERE.txt', 'THIRD-PARTY-NOTICES.txt'
$staged = @(Get-ChildItem $zipRoot -Recurse -File | ForEach-Object { $_.FullName.Substring($stage.Length + 1) } | Sort-Object)
if (Compare-Object $expected $staged) {
    throw "The zip's Amisona folder would hold [$($staged -join ', ')], not [$($expected -join ', ')]."
}

foreach ($name in $expected) {
    if (-not $startHere.Contains($name)) {
        throw "START-HERE.txt doesn't mention $name, so its removal steps don't cover the whole zip."
    }
}

# Each entry is added by name. Compress-Archive and ZipFile.CreateFromDirectory write "Amisona\..." with a backslash in
# Windows PowerShell, which the zip format doesn't allow and some unzip tools misread.
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
try {
    $stream = [System.IO.File]::Open($zip, [System.IO.FileMode]::CreateNew)
    try {
        $archive = New-Object System.IO.Compression.ZipArchive -ArgumentList $stream, ([System.IO.Compression.ZipArchiveMode]::Create)
        try {
            foreach ($name in $expected) {
                [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
                    $archive, (Join-Path $stage $name), "Amisona/$name", [System.IO.Compression.CompressionLevel]::Optimal) | Out-Null
            }
        }
        finally {
            $archive.Dispose()
        }
    }
    finally {
        $stream.Dispose()
    }

    # Read the zip back: it must hold exactly the expected files, all inside the Amisona folder.
    $archive = [System.IO.Compression.ZipFile]::OpenRead($zip)
    try {
        $zipped = @($archive.Entries | ForEach-Object FullName | Sort-Object)
    }
    finally {
        $archive.Dispose()
    }

    $expectedInZip = @($expected | ForEach-Object { "Amisona/$_" })
    if (Compare-Object $expectedInZip $zipped) {
        throw "The zip holds [$($zipped -join ', ')], not [$($expectedInZip -join ', ')]."
    }
}
catch {
    # A zip that failed its own check must not stay.
    if (Test-Path $zip) {
        Remove-Item -Force $zip
    }

    throw
}

"Wrote $zip"
Get-ChildItem $stage | ForEach-Object { "  $($_.Name)  $([Math]::Round($_.Length / 1MB, 2)) MB" }
"Version:  $version (tag $tag); Amisona.exe says $exeVersion"
".NET:     Runtime $runtimeVersion, Windows Desktop Runtime $desktopVersion"
"Download: $downloadLink"
"Size:     $([Math]::Round((Get-Item $zip).Length / 1MB, 1)) MB ($((Get-Item $zip).Length) bytes)"
"SHA-256:  $((Get-FileHash $zip -Algorithm SHA256).Hash)"
if ($changes -and $changes.Count -gt 0) {
    'WARNING: built with uncommitted changes. This zip is a trial build: don''t release it.'
}
