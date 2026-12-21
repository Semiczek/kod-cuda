param(
    [Parameter(Mandatory=$true)][string]$Path,
    [ValidateRange(1,80)][int]$Files=48
)
$ErrorActionPreference='Stop'
$Path = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Path)
if (Test-Path -LiteralPath $Path) {throw 'Use a new empty path.'}
$dir = [System.IO.Directory]::CreateDirectory($Path)
$random = [Random]::new(7051)
$utf8 = [System.Text.UTF8Encoding]::new($false)
$operators = @('+','*','-','/','%')
for ($f = 0; $f -lt $Files; $f++) {
    $source = [System.Text.StringBuilder]::new()
    for ($i = 0; $i -lt 768; $i++) {
        $op = $operators[$random.Next(5)]
        [void]$source.AppendLine(('row[{0}] = values[{1}] {2} {3} + offset{4};' -f $i,$random.Next(200),$op,$random.Next(1,256),$random.Next(12)))
    }
    [System.IO.File]::WriteAllText((Join-Path $dir.FullName "sample-$f.js"),$source.ToString(),$utf8)
}
