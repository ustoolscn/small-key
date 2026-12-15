$ErrorActionPreference='Stop'
Push-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
try {
    . .\scripts\compile.ps1
    & $csc @base /target:exe /out:.checks\Check.exe /main:SmallKey.Check tests\Windows\*.cs src\Windows\*.cs
    if($LASTEXITCODE -ne 0){throw '编译验证程序失败'}
    & .\.checks\Check.exe
    if($LASTEXITCODE -ne 0){throw '验证失败'}
}finally{Pop-Location}
