# Tek dosya HEIC_Donustur.exe derleme scripti (ek arac/SDK gerektirmez, Windows csc.exe kullanir).
$ErrorActionPreference = 'Stop'

$root = $PSScriptRoot
if (-not $root) { $root = Split-Path -Parent $MyInvocation.MyCommand.Path }

$psMain = Join-Path $root "HEIC_Donustur.ps1"
$psDup  = Join-Path $root "PhotoDuplicateFinder.ps1"
$csFile = Join-Path $root "Launcher.cs"
$csOnizleme = Join-Path $root "Onizleme.cs"
$logoPng = Join-Path $root "logo.png"
if (-not (Test-Path -LiteralPath $logoPng)) {
    $logoPng = Join-Path $root "assets\logo.png"
}
if (-not (Test-Path -LiteralPath $logoPng)) {
    throw "logo.png bulunamadi ($root veya assets\logo.png)."
}

$assetsDir      = Join-Path $root "assets"
$icoPath        = Join-Path $assetsDir "icon.ico"
$headerLogoPath = Join-Path $assetsDir "logo_header.png"
$outExe         = Join-Path $root "HEIC_Donustur.exe"

function Build-IconsFromPng([string]$SourcePng, [string]$OutIco, [string]$OutHeaderPng) {
    Add-Type -AssemblyName System.Drawing

    $dir = Split-Path -Parent $OutIco
    if (-not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir | Out-Null }

    $srcImg = [System.Drawing.Image]::FromFile($SourcePng)
    try {
        function Resize-Square([System.Drawing.Image]$img, [int]$size) {
            $bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
            $g = [System.Drawing.Graphics]::FromImage($bmp)
            $g.CompositingMode    = [System.Drawing.Drawing2D.CompositingMode]::SourceCopy
            $g.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
            $g.InterpolationMode  = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
            $g.SmoothingMode      = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
            $g.PixelOffsetMode    = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
            $g.Clear([System.Drawing.Color]::Transparent)

            # En-boy oranini koruyarak kareye sigdir
            $ratio = [Math]::Min($size / [double]$img.Width, $size / [double]$img.Height)
            $w = [int][Math]::Round($img.Width * $ratio)
            $h = [int][Math]::Round($img.Height * $ratio)
            $x = [int][Math]::Floor(($size - $w) / 2.0)
            $y = [int][Math]::Floor(($size - $h) / 2.0)

            $ia = New-Object System.Drawing.Imaging.ImageAttributes
            $ia.SetWrapMode([System.Drawing.Drawing2D.WrapMode]::TileFlipXY)
            $destRect = New-Object System.Drawing.Rectangle($x, $y, $w, $h)
            $g.DrawImage($img, $destRect, 0, 0, $img.Width, $img.Height, [System.Drawing.GraphicsUnit]::Pixel, $ia)
            $ia.Dispose()
            $g.Dispose()
            return $bmp
        }

        # Header icin keskin 128x128 PNG
        $hdrBmp = Resize-Square $srcImg 128
        try {
            $hdrBmp.Save($OutHeaderPng, [System.Drawing.Imaging.ImageFormat]::Png)
        } finally {
            $hdrBmp.Dispose()
        }

        # Coklu cozunurluklu .ico (16, 32, 48, 64, 128, 256)
        $sizes = @(16, 32, 48, 64, 128, 256)
        $pngBlobs = New-Object System.Collections.Generic.List[byte[]]
        foreach ($sz in $sizes) {
            $bmp = Resize-Square $srcImg $sz
            $ms = New-Object System.IO.MemoryStream
            try {
                $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
                $pngBlobs.Add($ms.ToArray())
            } finally {
                $ms.Dispose()
                $bmp.Dispose()
            }
        }

        $fs = [System.IO.File]::Create($OutIco)
        $bw = New-Object System.IO.BinaryWriter($fs)
        try {
            # ICONDIR header
            $bw.Write([uint16]0)
            $bw.Write([uint16]1)
            $bw.Write([uint16]$sizes.Count)

            $offset = 6 + (16 * $sizes.Count)
            for ($i = 0; $i -lt $sizes.Count; $i++) {
                $sz = $sizes[$i]
                $b = if ($sz -ge 256) { [byte]0 } else { [byte]$sz }
                $bw.Write($b)            # Width
                $bw.Write($b)            # Height
                $bw.Write([byte]0)       # ColorCount
                $bw.Write([byte]0)       # Reserved
                $bw.Write([uint16]1)     # Planes
                $bw.Write([uint16]32)    # BitCount
                $bw.Write([uint32]$pngBlobs[$i].Length)
                $bw.Write([uint32]$offset)
                $offset += $pngBlobs[$i].Length
            }
            foreach ($blob in $pngBlobs) {
                $bw.Write($blob)
            }
        } finally {
            $bw.Dispose()
            $fs.Dispose()
        }
    } finally {
        $srcImg.Dispose()
    }
}

# --- Gomulu HEIC cozucu: Magick.NET (Apache-2.0, https://github.com/dlemstra/Magick.NET) ---
# DLL'ler depoda tutulmaz; ilk derlemede nuget.org'dan indirilip SHA-512 ile dogrulanir.
$cozucuDir = Join-Path $root "cozucu"
$surum = "15.1.2"
$paketler = @(
    @{ Id = "magick.net-q8-x64"; Sha512 = "G8CZWEuHqmVLe1kDUhGkG/QimO4zVw6h5jfVrfFBOku/TcVjxvifi7He99kgD1LQ8+AmA6OUsZglyp+o3GQDKA=="
       Dosyalar = @("lib/netstandard20/Magick.NET-Q8-x64.dll", "runtimes/win-x64/native/Magick.Native-Q8-x64.dll", "Notice.txt") },
    @{ Id = "magick.net.core"; Sha512 = "ioAeLK/m7W/3g/WIkHylmPEDItmtDR1YMfGaKJp8UG/03eFO7kYspbQrNZ8bqcPEn58WY9eeCjR1hnvLzsFm7Q=="
       Dosyalar = @("lib/netstandard20/Magick.NET.Core.dll") }
)

Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
if (-not (Test-Path -LiteralPath $cozucuDir)) { New-Item -ItemType Directory -Path $cozucuDir | Out-Null }
foreach ($paket in $paketler) {
    $nupkg = Join-Path $cozucuDir "$($paket.Id).$surum.nupkg"
    if (-not (Test-Path -LiteralPath $nupkg)) {
        Write-Host "Indiriliyor: $($paket.Id) $surum" -ForegroundColor Cyan
        [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
        (New-Object Net.WebClient).DownloadFile("https://api.nuget.org/v3-flatcontainer/$($paket.Id)/$surum/$($paket.Id).$surum.nupkg", $nupkg)
    }
    $sha = [Security.Cryptography.SHA512]::Create()
    $ozet = [Convert]::ToBase64String($sha.ComputeHash([IO.File]::ReadAllBytes($nupkg)))
    if ($ozet -ne $paket.Sha512) { throw "$nupkg beklenen SHA-512 ile uyusmuyor; silip yeniden deneyin." }

    $zip = [IO.Compression.ZipFile]::OpenRead($nupkg)
    try {
        foreach ($yol in $paket.Dosyalar) {
            $hedef = Join-Path $cozucuDir (Split-Path $yol -Leaf)
            $okuyucu = $zip.GetEntry($yol).Open()
            $bellek = New-Object IO.MemoryStream
            try { $okuyucu.CopyTo($bellek) } finally { $okuyucu.Dispose() }
            # Ayni icerik zaten oradaysa yeniden yazma (antivirus yeni DLL'i kisa sure kilitleyebiliyor)
            $bellek.Position = 0
            $yeniOzet = (Get-FileHash -InputStream $bellek -Algorithm SHA256).Hash
            if (-not (Test-Path -LiteralPath $hedef) -or (Get-FileHash -LiteralPath $hedef -Algorithm SHA256).Hash -ne $yeniOzet) {
                [IO.File]::WriteAllBytes($hedef, $bellek.ToArray())
            }
        }
    } finally { $zip.Dispose() }
}

$csc = @(
    "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe",
    "C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe"
) | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1

if (-not $csc) {
    throw "csc.exe bulunamadi (.NET Framework 4.x gerekli)."
}

$netstandard = Join-Path (Split-Path $csc) 'netstandard.dll'

Write-Host "Derleniyor: KucukResim.dll" -ForegroundColor Cyan
& $csc /nologo /target:library /optimize+ /platform:x64 /codepage:65001 /reference:System.Drawing.dll `
    "/reference:$netstandard" "/reference:$cozucuDir\Magick.NET.Core.dll" "/reference:$cozucuDir\Magick.NET-Q8-x64.dll" `
    "/out:$cozucuDir\KucukResim.dll" (Join-Path $root "KucukResim.cs") (Join-Path $root "HeicOku.cs")
if ($LASTEXITCODE -ne 0) { throw "KucukResim.dll derlenemedi (cikis kodu: $LASTEXITCODE)." }

$cozucuKaynaklari = @()
$satirlar = @()
foreach ($dll in (@($paketler | ForEach-Object { $_.Dosyalar } | ForEach-Object { Split-Path $_ -Leaf }) + "KucukResim.dll")) {
    $kaynak = Join-Path $cozucuDir $dll
    $satirlar += "$dll|$((Get-FileHash -LiteralPath $kaynak -Algorithm SHA256).Hash)"
    $giris = [IO.File]::OpenRead($kaynak)
    $cikis = [IO.File]::Create("$kaynak.gz")
    $gz = New-Object IO.Compression.GZipStream($cikis, [IO.Compression.CompressionLevel]::Optimal)
    try { $giris.CopyTo($gz) } finally { $gz.Dispose(); $cikis.Dispose(); $giris.Dispose() }
    $cozucuKaynaklari += "/resource:$kaynak.gz,$dll.gz"
}
$liste = Join-Path $cozucuDir "cozucu.txt"
[IO.File]::WriteAllLines($liste, $satirlar)
$cozucuKaynaklari += "/resource:$liste,cozucu.txt"

Write-Host "Logo isleniyor: $logoPng -> $icoPath" -ForegroundColor Cyan
Build-IconsFromPng -SourcePng $logoPng -OutIco $icoPath -OutHeaderPng $headerLogoPath

Write-Host "Derleniyor: $outExe" -ForegroundColor Cyan
& $csc `
    /nologo `
    /target:winexe `
    /optimize+ `
    /platform:anycpu `
    /codepage:65001 `
    /reference:System.Windows.Forms.dll `
    /reference:System.Drawing.dll `
    "/reference:$netstandard" `
    "/reference:$cozucuDir\Magick.NET.Core.dll" `
    "/reference:$cozucuDir\Magick.NET-Q8-x64.dll" `
    $cozucuKaynaklari `
    /win32icon:$icoPath `
    "/resource:$psMain,HEIC_Donustur.ps1" `
    "/resource:$psDup,PhotoDuplicateFinder.ps1" `
    "/resource:$headerLogoPath,logo_header.png" `
    "/out:$outExe" `
    $csFile $csOnizleme (Join-Path $root "HeicOku.cs")

if ($LASTEXITCODE -ne 0) {
    throw "Derleme basarisiz (cikis kodu: $LASTEXITCODE)."
}

$info = Get-Item -LiteralPath $outExe
Write-Host ("Basarili! {0} ({1:N1} KB)" -f $info.FullName, ($info.Length / 1KB)) -ForegroundColor Green
