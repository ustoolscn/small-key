$ErrorActionPreference='Stop'
Push-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
try {
    [void][IO.Directory]::CreateDirectory((Join-Path $pwd '.checks'))
    $csc=Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    & $csc /nologo /platform:x64 /codepage:65001 /out:.checks\Check.exe /win32manifest:src\app.manifest /r:System.Drawing.dll /r:System.Windows.Forms.dll tests\Isolation.cs tests\Check.cs tests\Flows.cs tests\Features.cs /main:QiKey.Check /r:System.Web.Extensions.dll /r:System.Net.Http.dll /r:System.Security.dll /r:tools\zxing.dll /resource:tools\reader.gz,reader.gz src\*.cs
    if($LASTEXITCODE -ne 0){throw '编译验证程序失败'}
    & .\.checks\Check.exe
    if($LASTEXITCODE -ne 0){throw '验证失败'}
}finally{Pop-Location}


