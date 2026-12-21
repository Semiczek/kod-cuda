param(
    [string]$Exe = (Join-Path $PSScriptRoot 'bin\KodCUDA.exe'),
    [string]$Scratch = (Join-Path ([System.IO.Path]::GetTempPath()) ('KodCUDA-' + [guid]::NewGuid().ToString('N'))),
    [switch]$Cuda
)
$ErrorActionPreference='Stop'
$Scratch = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Scratch)
if (Test-Path -LiteralPath $Scratch) {throw 'Use a new empty path.'}
$dir = [System.IO.Directory]::CreateDirectory($Scratch).FullName
$utf8 = [System.Text.UTF8Encoding]::new($false)
$created = [Collections.Generic.List[string]]::new()
$script:checks = 0
function Write-KodSample([string]$file, [string]$text) {
    $target = Join-Path $dir $file
    [System.IO.File]::WriteAllText($target, $text, $utf8)
    $created.Add($target)
    return $target
}
function Invoke-KodFixture {
    $line = & $Exe @args --no-cache --json
    if ($LASTEXITCODE -ne 0) {throw $line}
    return ($line | ConvertFrom-Json)
}
function Assert-Kod([bool]$value, [string]$message) {
    if (!$value) {throw $message}
    $script:checks++
}
$deps = Join-Path $dir 'node_modules'
$nested = Join-Path $dir 'sub'
[void][System.IO.Directory]::CreateDirectory($deps)
try {
    $text = (0..7 | ForEach-Object {"dst[$_] = values[$_] * $($_ + 12) + scale;"}) -join [Environment]::NewLine
    $first = Write-KodSample 'first.cs' $text
    $second = Write-KodSample 'same source.cs' ("// comment" + [Environment]::NewLine + $text.Replace(' = ','='))
    $near = Write-KodSample 'changed.cs' $text.Replace(' * 15 ', ' * 35 ')
    $empty = Write-KodSample 'empty.cs' 'using System;'
    $null = Write-KodSample 'node_modules\ignore.ts' $text
    $null = Write-KodSample '.private.cs' $text
    $null = Write-KodSample 'unrelated.dat' $text
    $null = Write-KodSample 'bad.cs' ("bad" + [char]0 + "binary")
    $null = Write-KodSample 'small.js' 'let x = 1;'
    $r = Invoke-KodFixture $dir
    Assert-Kod ($r.ok -and $r.files -eq 5 -and $r.ignoredDirs -eq 1 -and $r.skipped -eq 2) 'Input filters'
    Assert-Kod ($r.engine -eq 'cpu' -and $r.blocks -eq 3 -and $r.pairs -eq 3) 'Small auto input'
    Assert-Kod ($r.matches.Count -ge 2 -and $r.matches[0].similarityPercent -eq 100) 'Exact copy'
    $r = Invoke-KodFixture $first --against $second --min 100
    Assert-Kod ($r.pairs -eq 1 -and $r.matches.Count -eq 1 -and $r.matches[0].right.first -eq 2) 'Locations, comments and spacing'
    $r = Invoke-KodFixture $first --against $near
    Assert-Kod ($r.matches.Count -eq 1 -and $r.matches[0].similarityPercent -lt 100) 'Changed block'
    $r = Invoke-KodFixture $first --against $near --min 100
    Assert-Kod ($r.matches.Count -eq 0) 'High cutoff'
    $r = Invoke-KodFixture $first --against $dir --top 1
    Assert-Kod ($r.pairs -eq 2 -and $r.matches.Count -eq 1 -and $r.matches[0].right.file -eq 'same source.cs') 'File against its folder'
    $r = Invoke-KodFixture $dir --against $first --top 1
    Assert-Kod ($r.pairs -eq 2 -and $r.matches.Count -eq 1 -and $r.matches[0].left.file -eq 'same source.cs' -and $r.matches[0].right.file -eq 'first.cs') 'Folder against its file'
    [void][System.IO.Directory]::CreateDirectory($nested)
    $null = Write-KodSample 'sub\copy.cs' $text
    $r = Invoke-KodFixture $dir --against ($nested + '\') --top 1
    Assert-Kod ($r.pairs -eq 3 -and $r.matches[0].right.file -eq 'copy.cs') 'Parent against its subfolder'
    $r = Invoke-KodFixture $nested --against $dir --top 1
    Assert-Kod ($r.pairs -eq 3 -and $r.matches[0].left.file -eq 'copy.cs') 'Subfolder against its parent'
    $r = Invoke-KodFixture $empty
    Assert-Kod ($r.pairs -eq 0 -and $r.engine -eq 'none' -and $r.warning) 'Empty file'
    $bad = & $Exe $first --min 110 --json
    Assert-Kod ($LASTEXITCODE -ne 0 -and !($bad | ConvertFrom-Json).ok) 'Wrong options'
    $null = Write-KodSample 'repeat.cs' (($text + [Environment]::NewLine) * 124)
    $r = Invoke-KodFixture $dir --engine cpu --top 100
    foreach ($match in $r.matches) {
        Assert-Kod ($match.left.file -ne $match.right.file -or $match.left.last -lt $match.right.first) 'Overlapping ranges'
    }
    if ($Cuda) {
        $gpu = Invoke-KodFixture $dir --engine cuda --verify --top 100
        Assert-Kod ($gpu.verified -and $gpu.engine -eq 'cuda' -and $gpu.blocks -gt 256) 'GPU result mismatch'
        Assert-Kod ($gpu.matches.Count -eq $r.matches.Count -and $gpu.matches.Count -gt 0) 'Candidate count'
        $cross = Invoke-KodFixture $first --against $dir --engine cuda --verify --top 1
        Assert-Kod ($cross.verified -and $cross.matches[0].similarityPercent -eq 100) 'Cross comparison'
    }
    Write-Output ("PASS  $script:checks checks. CPU + input filters + matching + limits + JSON. CUDA verified = " + $Cuda.IsPresent)
} finally {
    # Only the named files created in this test and empty test folders are removed.
    foreach ($file in $created) { [System.IO.File]::Delete($file) }
    if ([System.IO.Directory]::Exists($nested)) { [System.IO.Directory]::Delete($nested, $false) }
    [System.IO.Directory]::Delete($deps, $false)
    [System.IO.Directory]::Delete($dir, $false)
}
