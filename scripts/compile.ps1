# Build the same embedded resources for the GUI and its isolated tests.
$ErrorActionPreference='Stop'
$csc=Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path $csc)) {throw '未找到 .NET Framework 4.x C# 编译器'}
[void][IO.Directory]::CreateDirectory((Join-Path $pwd '.checks'))
Add-Type -AssemblyName System.Drawing
$logo=[Drawing.Image]::FromFile((Join-Path $pwd 'src\Shared\Assets\Bee.png'))
$binary=[IO.BinaryWriter]::new([IO.File]::Create((Join-Path $pwd '.checks\SmallKey.ico')))
try {
    $sizes=@(16,32,48,64,128,256)
    $binary.Write([uint16]0);$binary.Write([uint16]1);$binary.Write([uint16]$sizes.Count)
    $start=6+16*$sizes.Count
    $frames=@()
    foreach($size in $sizes) {
        $bmp=[Drawing.Bitmap]::new($logo,$size,$size)
        $mem=[IO.MemoryStream]::new()
        $bmp.Save($mem,[Drawing.Imaging.ImageFormat]::Png)
        $binary.Write([byte]($size%256));$binary.Write([byte]($size%256))
        $binary.Write([uint16]0);$binary.Write([uint16]1);$binary.Write([uint16]32)
        $binary.Write([int]$mem.Length);$binary.Write([int]$start)
        $start+=$mem.Length;$frames+=,($mem.ToArray())
        $mem.Dispose();$bmp.Dispose()
    }
    foreach($frame in $frames){$binary.Write([byte[]]$frame)}
}finally{$binary.Dispose();$logo.Dispose()}
$file=[IO.File]::Create((Join-Path $pwd '.checks\reader.gz'))
$gzip=[IO.Compression.GZipStream]::new($file,[IO.Compression.CompressionMode]::Compress)
try {$data=[IO.File]::ReadAllBytes((Join-Path $pwd 'src\Windows\vendor\ZXing.Net\zxing.dll'));$gzip.Write($data,0,$data.Length)} finally {$gzip.Dispose();$file.Dispose()}
$base=@('/nologo','/optimize+','/platform:x64','/codepage:65001','/win32icon:.checks\SmallKey.ico','/win32manifest:src\Windows\app.manifest',
    '/r:System.Web.Extensions.dll','/r:System.Security.dll','/r:System.Windows.Forms.dll','/r:System.Drawing.dll',
    '/r:System.Net.Http.dll','/r:src\Windows\vendor\ZXing.Net\zxing.dll','/resource:.checks\reader.gz,reader.gz','/resource:src\Windows\vendor\ZXing.Net\Apache-2.0.txt,Apache.txt',
    '/resource:src\Shared\Assets\Card.png,Card.png','/resource:src\Shared\Assets\Bee.png,Bee.png','/resource:src\Shared\Assets\Schema.sql,Schema.sql',
    '/lib:WPF','/r:UIAutomationClient.dll','/r:UIAutomationTypes.dll','/r:WindowsBase.dll')
$base[($base.IndexOf('/lib:WPF'))]='/lib:'+(Join-Path (Split-Path -Parent $csc) 'WPF')
