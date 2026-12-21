param(
    [string]$Exe = (Join-Path $PSScriptRoot 'bin\KodCUDA.exe'),
    [string]$Scratch = (Join-Path ([System.IO.Path]::GetTempPath()) ('KodCUDA-cache-' + [guid]::NewGuid().ToString('N'))),
    [switch]$Cuda
)
$ErrorActionPreference = 'Stop'
$Scratch = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Scratch)
if (Test-Path -LiteralPath $Scratch) { throw 'Use a new empty path.' }
$dir = [IO.Directory]::CreateDirectory($Scratch).FullName
$a = [IO.Directory]::CreateDirectory((Join-Path $dir 'input A')).FullName
$b = [IO.Directory]::CreateDirectory((Join-Path $dir 'input B')).FullName
# Exercise a long TEMP path even on short CI workspaces. The final .kdc
# fits under MAX_PATH, but appending a GUID to that file name would not.
$cache = Join-Path $dir ('cache'.PadRight([Math]::Max(5,172 - $dir.Length), 'x'))
$encoding = [Text.UTF8Encoding]::new($false)
$script:checks = 0
function Assert-KodCache([bool]$value, [string]$message) {
    if (!$value) { throw $message }
    $script:checks++
}
function Invoke-KodCache {
    $out = & $Exe @args --json
    if ($LASTEXITCODE -ne 0) { throw $out }
    return ($out | ConvertFrom-Json)
}
function Compare-KodCache([int]$hits, [int]$misses) {
    $ref = Invoke-KodCache @args --no-cache
    $actual = Invoke-KodCache @args --cache-dir $cache
    Assert-KodCache (!$ref.cache.enabled -and $actual.cache.enabled) 'Cache flag'
    Assert-KodCache ($actual.cache.hits -eq $hits -and $actual.cache.misses -eq $misses) ('Hit count ' + ($actual.cache | ConvertTo-Json))
    foreach ($k in @('files','skipped','oversizedLines','ignoredDirs','blocks','pairs','matches','engine')) {
        $one = ConvertTo-Json -InputObject $ref.$k -Depth 6 -Compress
        $two = ConvertTo-Json -InputObject $actual.$k -Depth 6 -Compress
        Assert-KodCache ($one -ceq $two) ('Different results for ' + $k)
    }
    return $actual
}
$f = Join-Path $a '01.cs'
$g = Join-Path $a '02.cs'
$h = Join-Path $a '03.cs'
$renamed = Join-Path $a '00.cs'
$z = Join-Path $b 'token.cs'
$locked = Join-Path $dir 'not a directory'
$text = (0..20 | ForEach-Object {"dst[$_] = values[$_] * $($_ + 12) + scale;"}) -join [Environment]::NewLine
try {
    [IO.File]::WriteAllText($f,$text,$encoding)
    [IO.File]::WriteAllText($g,("// prefix" + [Environment]::NewLine + $text),$encoding)
    [IO.File]::WriteAllText($h,("value = 1" + [Environment]::NewLine + ("x"*1025)),$encoding)
    [IO.File]::WriteAllText($z,("prefix = novel_symbol" + [Environment]::NewLine + $text),[Text.Encoding]::Unicode)
    $r = Compare-KodCache 0 3 $a
    Assert-KodCache ($r.cache.writes -eq 1 -and $r.matches.Count -gt 0 -and $r.oversizedLines -eq 1) 'Cold cache'
    $snapshot = @(Get-ChildItem -LiteralPath $r.cache.directory -File -Filter '*.kdc')[0].FullName
    $r = Compare-KodCache 3 0 $a --top 100 --min 30
    Assert-KodCache ($r.cache.writes -eq 0 -and !$r.cache.warning) 'Warm cache must not write'
    $stamp = [IO.File]::GetLastWriteTimeUtc($f)
    $edit = $text.Replace('values','unique').Replace(' * 15 ',' * 88 ')
    Assert-KodCache ($edit.Length -eq $text.Length) 'Fixture lengths'
    [IO.File]::WriteAllText($f,$edit,$encoding)
    [IO.File]::SetLastWriteTimeUtc($f,$stamp)
    $r = Compare-KodCache 2 1 $a --min 100
    Assert-KodCache ($r.matches.Count -eq 0 -and $r.cache.writes -eq 1) 'Same-size, same-time change'
    $r = Compare-KodCache 3 0 $a
    Assert-KodCache ($r.cache.writes -eq 0) 'Reindex persisted'
    [IO.File]::Move($g,$renamed)
    $r = Compare-KodCache 3 0 $a --min 30
    [IO.File]::Delete($h)
    $r = Compare-KodCache 2 0 $a
    Assert-KodCache ($r.files -eq 2 -and $r.oversizedLines -eq 0) 'Dropped file'
    [IO.File]::WriteAllText($h,$text,$encoding)
    $r = Compare-KodCache 2 1 $a
    [IO.File]::WriteAllBytes($snapshot,[byte[]](3,2,1))
    $r = Compare-KodCache 0 3 $a
    Assert-KodCache ($r.cache.warning -and $r.cache.writes -eq 1) 'Truncation fallback'
    $corrupt = [IO.File]::ReadAllBytes($snapshot)
    $corrupt[45] = $corrupt[45] -bxor 1
    [IO.File]::WriteAllBytes($snapshot,$corrupt)
    $r = Compare-KodCache 0 3 $a
    Assert-KodCache ($r.cache.warning -and $r.cache.writes -eq 1) 'Checksum fallback'
    $r = Compare-KodCache 3 0 $a
    Assert-KodCache (!$r.cache.warning) 'Recovery'
    $r = Compare-KodCache 3 1 $b --against $a --top 100
    $r = Compare-KodCache 4 0 $a --against $b --top 100
    $r = Compare-KodCache 2 1 $f --against $a
    $r = Compare-KodCache 2 1 $a
    [IO.File]::WriteAllText($locked,'Test',$encoding)
    $r = Invoke-KodCache $a --cache-dir $locked
    Assert-KodCache (!$r.cache.enabled -and $r.cache.warning -and $r.ok) 'Unavailable cache fallback'
    $invalid = & $Exe $a --no-cache --cache-dir $cache --json
    Assert-KodCache ($LASTEXITCODE -ne 0 -and !($invalid | ConvertFrom-Json).ok) 'Conflicting flags'
    if ($Cuda) {
        $r = Compare-KodCache 3 0 $a --engine cuda --verify
        Assert-KodCache ($r.verified -and $r.engine -eq 'cuda') 'GPU warm scan'
    }
    # A nested file must remain on the right, even when both roots are cached.
    # End on a successful command so the negative CLI test above does not
    # leave its expected exit status with the PowerShell Actions runner.
    $r = Compare-KodCache 3 0 $a --against $f --min 30
    Assert-KodCache ($r.pairs -gt 0 -and $r.matches[0].right.file -eq '01.cs') 'Cached folder against its file'
    $r = Compare-KodCache 2 1 $a
    Assert-KodCache ($r.files -eq 3) 'Whole root after a nested comparison'
    Write-Output "PASS  $script:checks checks. Cache reuse, edits, renames, additions, removals, ordering, cross-input, checksum, fallback, options."
} finally {
    foreach ($file in @($f,$g,$h,$renamed,$z,$locked)) { [IO.File]::Delete($file) }
    foreach ($d in @($a,$b)) { [IO.Directory]::Delete($d,$false) }
    if (Test-Path -LiteralPath $cache) {
        foreach ($version in Get-ChildItem -LiteralPath $cache -Directory) {
            foreach ($file in Get-ChildItem -LiteralPath $version.FullName -File -Filter '*.kdc') {
                if ($file.Name -match '^[0-9A-F]{64}\.kdc$') { [IO.File]::Delete($file.FullName) }
            }
            [IO.Directory]::Delete($version.FullName,$false)
        }
        [IO.Directory]::Delete($cache,$false)
    }
    [IO.Directory]::Delete($dir,$false)
}
