# Compile only the bundled sources. Keep the calling directory for relative inputs.
$ErrorActionPreference = 'Stop'
$folder = [IO.Path]::Combine([IO.Path]::GetTempPath(), 'KodCUDA-run-' + [Guid]::NewGuid().ToString('N'))
$program = [IO.Path]::Combine($folder,'KodCUDA.exe')
try {
    & (Join-Path $PSScriptRoot 'build.ps1') -OutDir $folder
    & $program @args
    $code = $LASTEXITCODE
} finally {
    if ([IO.File]::Exists($program)) { [IO.File]::Delete($program) }
    if ([IO.Directory]::Exists($folder)) { [IO.Directory]::Delete($folder,$false) }
}
exit $code
