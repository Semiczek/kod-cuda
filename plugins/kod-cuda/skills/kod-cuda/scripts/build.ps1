param([string]$OutDir=(Join-Path $PSScriptRoot 'bin'))
$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
[void][System.IO.Directory]::CreateDirectory($OutDir)
$binary = Join-Path $OutDir 'KodCUDA.exe'
$source = @('Program.cs','Sources.cs','SourceCache.cs','Compare.cs','Cuda.cs') | ForEach-Object {Join-Path $PSScriptRoot $_}
& $compiler /nologo /target:exe /platform:x64 /unsafe /optimize+ /codepage:65001 /r:System.Web.Extensions.dll "/resource:$PSScriptRoot\pairs.ptx,pairs.ptx" "/out:$binary" @source
if ($LASTEXITCODE -ne 0) {throw 'Build failed.'}
