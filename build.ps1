param([string]$OutDir=(Join-Path $PSScriptRoot 'bin'))
$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot 'plugins\kod-cuda\skills\kod-cuda\scripts\build.ps1') -OutDir $OutDir
