param(
    [Parameter(Mandatory=$true)][string]$Path,
    [string]$Exe = (Join-Path $PSScriptRoot 'bin\KodCUDA.exe'),
    [ValidateRange(1,7)][int]$Rounds = 3
)
$ErrorActionPreference = 'Stop'
$baseline = $null
# Warm the file cache before the first timed CPU/GPU pair.
$warmup = & $Exe $Path --json
if ($LASTEXITCODE -ne 0) {throw $warmup}
$initial = $warmup | ConvertFrom-Json
if (!$initial.ok -or $initial.cache.warning) {throw $warmup}
$baseline = ConvertTo-Json -InputObject $initial.matches -Compress -Depth 6
for ($i=1; $i -le $Rounds; $i++) {
    $engines = if ($i % 2 -eq 1) { 'cpu','cuda' } else { 'cuda','cpu' }
    foreach ($engine in $engines) {
        $clock = [Diagnostics.Stopwatch]::StartNew()
        $line = & $Exe $Path --engine $engine --json
        $clock.Stop()
        if ($LASTEXITCODE -ne 0) {throw $line}
        $r = $line | ConvertFrom-Json
        if (!$r.ok -or $r.engine -ne $engine) {throw 'Expected engine was not used.'}
        if ($r.cache.warning -or $r.cache.hits -ne $r.files) {throw 'Expected unchanged, cached inputs.'}
        $hits = ConvertTo-Json -InputObject $r.matches -Compress -Depth 6
        if ($baseline -ne $hits) {throw 'Results differ.'}
        [pscustomobject]@{
            Round = $i; Engine = $engine; Files = $r.files; Blocks = $r.blocks; Pairs = $r.pairs
            CacheHits = $r.cache.hits; CacheMisses = $r.cache.misses
            PrepareMs = $r.timingMs.prepare; CompareMs = $r.timingMs.$engine
            TotalMs = $r.timingMs.total; WallMs = $clock.ElapsedMilliseconds
        }
    }
}
