# Fails if the staged changes add personal data. Runs as the git pre-commit hook
# (.githooks/pre-commit) and can also be run by hand before committing.
# Any error stops the script with a failure, so a broken scan never reports "clean".
$ErrorActionPreference = 'Stop'

# The patterns are written so they don't match their own text: this script scans itself too.
$patterns = @(
    '[A-Za-z]:[\\/]+Users[\\/]',         # Windows user-profile paths, with back, forward or doubled slashes
    '/[a-z]/Users/',                     # the same paths as Git Bash writes them
    '@gmail\.com',                       # personal email addresses
    '[\u0027\u2019]s (Buds|AirPods|Pods|iPhone|iPad|Galaxy|Pixel|Beats)'   # device names built from a person's name
)
if ($env:USERNAME) {
    $patterns += [regex]::Escape($env:USERNAME)   # the Windows user name
}

# Images are the only binary files expected in this repo (app icons); other binaries can't be scanned.
$allowedBinary = '\.(png|ico|jpg|jpeg|gif|webp)$'

function Invoke-Git {
    $output = & git -c core.quotePath=false @args
    if ($LASTEXITCODE -ne 0) {
        throw "git $($args -join ' ') failed with exit code $LASTEXITCODE."
    }
    $output
}

# Read git's output as UTF-8 so curly apostrophes and accented letters survive.
$previousEncoding = [Console]::OutputEncoding
[Console]::OutputEncoding = [Text.Encoding]::UTF8
try {
    # ':/' is the repo root, so the scan covers the whole repo wherever it runs from.
    # '--' is quoted so PowerShell passes it to git instead of treating it as its own end-of-parameters marker.
    # Deleted files are skipped (--diff-filter=d), so removing an old binary stays possible.
    $numstat = Invoke-Git diff --cached --numstat --no-renames --diff-filter=d '--' ':/'
    $diff = Invoke-Git diff --cached -U0 '--' ':/'
    # Every added, copied, renamed or modified path (not deleted ones), including empty and binary files.
    $names = Invoke-Git diff --cached --name-only --diff-filter=d '--' ':/'
}
finally {
    [Console]::OutputEncoding = $previousEncoding
}

$problems = @()

# Binary files show as "-<tab>-<tab>path" in numstat. PowerShell 5.1's ">" writes UTF-16,
# which git treats as binary, so a text file saved that way would otherwise go unscanned.
foreach ($line in $numstat) {
    if ($line -match '^-\t-\t(?<path>.+)$' -and $Matches.path -notmatch $allowedBinary) {
        $problems += "binary file can't be scanned (save it as UTF-8 text): $($Matches.path)"
    }
}

# Added lines only, so removing personal data stays possible; plus every new or changed file name.
$scanned = @($diff | Where-Object { $_ -like '+*' }) + @($names)
foreach ($hit in ($scanned | Select-String -Pattern $patterns)) {
    $problems += $hit.Line
}

if ($problems.Count -gt 0) {
    $problems | ForEach-Object { [Console]::Error.WriteLine($_) }
    [Console]::Error.WriteLine('Personal data or an unscannable file in staged changes. Use generic names, then stage again.')
    exit 1
}
'privacy scan: clean'
