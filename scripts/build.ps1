$ErrorActionPreference='Stop'
Push-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
try {
    . .\scripts\compile.ps1
    [void][IO.Directory]::CreateDirectory((Join-Path $pwd '成品'))
    & $csc @base /target:winexe /out:成品\小密.exe src\Windows\*.cs
    if ($LASTEXITCODE -ne 0) {throw '小密编译失败'}
    Get-Item -LiteralPath '成品\小密.exe' | Select-Object FullName,Length
} finally {Pop-Location}
