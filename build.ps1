$ErrorActionPreference='Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    $csc=Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    if (!(Test-Path $csc)) {throw '未找到 .NET Framework 4.x C# 编译器'}
    [void][IO.Directory]::CreateDirectory((Join-Path $PSScriptRoot '成品'))
    $base=@('/nologo','/target:winexe','/optimize+','/platform:x64','/codepage:65001','/win32icon:tools\QiKey.ico','/win32manifest:src\app.manifest','/r:System.Web.Extensions.dll','/r:System.Security.dll','/r:System.Windows.Forms.dll','/r:System.Drawing.dll')
    $file=[IO.File]::Create((Join-Path $pwd 'tools\reader.gz'))
    $gzip=[IO.Compression.GZipStream]::new($file,[IO.Compression.CompressionMode]::Compress)
    try {$data=[IO.File]::ReadAllBytes((Join-Path $pwd 'tools\zxing.dll'));$gzip.Write($data,0,$data.Length)} finally {$gzip.Dispose();$file.Dispose()}
    & $csc @base /r:System.Net.Http.dll /r:tools\zxing.dll /resource:tools\reader.gz,reader.gz /resource:tools\Apache-2.0.txt,Apache.txt /out:成品\栖钥简版.exe src\Core.cs src\Main.cs src\TypeOnce.cs src\Clip.cs src\Frame.cs src\Organizer.cs src\OrganizeDialog.cs src\Totp.cs src\Bind.cs src\Shortcuts.cs
    if ($LASTEXITCODE -ne 0) {throw '编译失败'}
    Get-Item -LiteralPath '成品\栖钥简版.exe' | Select-Object FullName,Length
} finally {Pop-Location}


