param(
    [string]$WorkDir,
    [switch]$GuiMode,
    [switch]$CheckCodecsOnly,
    [switch]$DoConvert,
    [switch]$DeleteHeic,
    [switch]$DeletePairedMov,
    [switch]$DeleteAae,
    [switch]$MoveExactDuplicates,
    [switch]$MoveLivePhotoMov,
    [switch]$MoveOtherVideos,
    [switch]$MoveResolutionDuplicates,
    [switch]$PreviewOnly,
    [ValidateRange(1, 100)][int]$JpegQuality = 90,
    [string]$CancelFile,
    [string]$DecoderDir
)

if ($GuiMode -or $CheckCodecsOnly) {
    try { [Console]::OutputEncoding = [System.Text.Encoding]::UTF8 } catch { }
}

if ($CheckCodecsOnly) {
    $heifOk = [bool](Get-AppxPackage -Name "*HEIFImageExtension*")
    $hevcOk = [bool](Get-AppxPackage -Name "*HEVCVideoExtension*")
    [Console]::WriteLine(("CODECS|{0}|{1}" -f ([int]$heifOk), ([int]$hevcOk)))
    exit 0
}

$scriptDir = $PSScriptRoot
if (-not $scriptDir) { $scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path }

if ($WorkDir) {
    $trimmed = $WorkDir.TrimEnd('\')
    $root = if ($trimmed -match '^[A-Za-z]:$') { "$trimmed\" } else { $trimmed }
    # Goreli yol mutlak yapilir: klasor haric tutma, dosyalarin tam yoluyla karsilastirir.
    # PowerShell 5.1, adinda [ ] olan bir klasorde baslatilinca konumunu kendi kurulum klasorune
    # ($PSHOME) ayarlar; o durumda surecin gercek calisma klasoru kullanilir.
    if (-not [System.IO.Path]::IsPathRooted($root)) {
        $konum = (Get-Location -PSProvider FileSystem).ProviderPath
        if ($konum -eq $PSHOME) { $konum = [Environment]::CurrentDirectory }
        $root = [System.IO.Path]::Combine($konum, $root)
    }
    $root = [System.IO.Path]::GetFullPath($root)
    if ($root.Length -gt 3) { $root = $root.TrimEnd('\') }
} else {
    $root = $scriptDir
}

. (Join-Path $scriptDir "PhotoDuplicateFinder.ps1")

$logLines = New-Object System.Collections.Generic.List[string]
function Write-Log([string]$msg, [ConsoleColor]$color = 'Gray') {
    if ($GuiMode) {
        $safeMsg = if ($null -eq $msg) { "" } else { $msg -replace "`r?`n", " " }
        [Console]::WriteLine(("LOG|{0}|{1}" -f $color.ToString(), $safeMsg))
    } else {
        Write-Host $msg -ForegroundColor $color
    }
    $logLines.Add($msg)
}

function Write-GuiProgress([int]$current, [int]$total, [string]$status) {
    if ($GuiMode) {
        $safeStatus = if ($null -eq $status) { "" } else { $status -replace "`r?`n", " " }
        [Console]::WriteLine(("PROGRESS|{0}|{1}|{2}" -f $current, $total, $safeStatus))
    }
}

# Arayuze sayisal sonuc bildirir (onizleme ve bitis ozeti bunlardan olusur).
function Write-Sayi([string]$ad, [long]$deger) {
    if ($GuiMode) { [Console]::WriteLine(("COUNT|{0}|{1}" -f $ad, $deger)) }
}

# Pencerede "Durdur"a basilinca arayuz bu dosyayi olusturur; islem yarida kesilmek yerine
# eldeki dosyayi bitirip duzgunce durur ve ozeti yine kaydeder.
function Test-Durdur { return [bool]($CancelFile -and (Test-Path -LiteralPath $CancelFile)) }

$Version = "1.6.1"

if (-not $GuiMode) {
    Write-Host ""
    Write-Host "  __  __  ___ ____  ____   " -ForegroundColor Cyan
    Write-Host " |  \/  ||_ _/ ___||  _ \  " -ForegroundColor Cyan
    Write-Host " | |\/| | | | |    | |_) | " -ForegroundColor Cyan
    Write-Host " | |  | | | | |___ |  _ <  " -ForegroundColor Cyan
    Write-Host " |_|  |_||___\____||_| \_\ " -ForegroundColor Cyan
    Write-Host "      HEIC  ->  JPG        " -ForegroundColor DarkCyan
    Write-Host ""
    Write-Host "  _  __    _    __  __ ___ _     ____    _    ___ __  __ " -ForegroundColor DarkGray
    Write-Host " | |/ /   / \  |  \/  |_ _| |   / ___|  / \  |_ _|  \/  |" -ForegroundColor DarkGray
    Write-Host " | ' /   / _ \ | |\/| || || |   \___ \ / _ \  | || |\/| |" -ForegroundColor DarkGray
    Write-Host " | . \  / ___ \| |  | || || |___ ___) / ___ \ | || |  | |" -ForegroundColor DarkGray
    Write-Host " |_|\_\/_/   \_\_|  |_|___|_____|____/_/   \_\___|_|  |_|" -ForegroundColor DarkGray
    Write-Host ""
}

Write-Log "=============================================" Cyan
Write-Log " HEIC -> JPEG Donusturucu  v$Version" Cyan
Write-Log " Klasor: $root" Cyan
Write-Log "=============================================" Cyan
if (-not $GuiMode) {
    Write-Log ""
    Write-Log "Hakkinda: Bu arac HEIC fotograflari JPEG'e cevirir; ciftlenen" DarkGray
    Write-Log "resimleri, AAE dosyalarini ve video/Live Photo dosyalarini" DarkGray
    Write-Log "duzenlemenize yardimci olur. Her adim icin ayri onay istenir." DarkGray
    Write-Log ""
}

# --- Gomulu cozucu (EXE surumu verir): varsa Windows eklentilerine gerek kalmaz ---
if ($DecoderDir) {
    try {
        Add-Type -Path (Join-Path $DecoderDir "Magick.NET.Core.dll") -ErrorAction Stop
        Add-Type -Path (Join-Path $DecoderDir "Magick.NET-Q8-x64.dll") -ErrorAction Stop
        (New-Object ImageMagick.MagickImage).Dispose()
    } catch {
        Write-Log "Gomulu cozucu yuklenemedi, Windows eklentileri kullanilacak: $($_.Exception.Message)" Yellow
        $DecoderDir = ""
    }
}

# --- HEIF/HEVC codec kontrolu (yalnizca gomulu cozucu yoksa ve donusturme icin gerekli) ---
function Assert-Codec {
    if ($DecoderDir) { return }
    $heifOk = [bool](Get-AppxPackage -Name "*HEIFImageExtension*")
    $hevcOk = [bool](Get-AppxPackage -Name "*HEVCVideoExtension*")
    if ($heifOk -and $hevcOk) { return }

    if ($GuiMode) {
        Write-Log "HATA: HEIF/HEVC Windows eklentileri kurulu degil. Once Microsoft Store'dan kurun." Red
        exit 2
    }
    Write-Host "Bu bilgisayarda HEIC fotograflari acmak icin gereken Windows eklentileri kurulu degil." -ForegroundColor Yellow
    Write-Host "Microsoft Store acilacak, asagidaki eklentileri kurup bu programi tekrar calistirin:" -ForegroundColor Yellow
    Write-Host "  1) HEIF Image Extensions" -ForegroundColor Yellow
    Write-Host "  2) HEVC Video Extensions from Device Manufacturer (ucretsiz surum)" -ForegroundColor Yellow
    Write-Host ""
    if (-not $heifOk) { Start-Process "ms-windows-store://pdp/?ProductId=9PMMSR1CGPWG" }
    if (-not $hevcOk) { Start-Process "ms-windows-store://pdp/?ProductId=9N4WGH0Z6VHQ" }
    Read-Host "Eklentileri kurduktan sonra bu programi tekrar calistirin. Kapatmak icin Enter'a basin"
    exit
}

# --- Islem secim menusu ---
function Ask-Menu {
    $secenekler = [ordered]@{
        1 = "HEIC -> JPEG donustur"
        2 = "AAE dosyalarini sil"
        3 = "Ciftlenen (ayni icerikli) resimleri tasi"
        4 = "Live Photo videolarini (.MOV) tasi"
        5 = "Diger video dosyalarini tasi"
        6 = "Farkli cozunurlukte ayni fotograflari bul (dusuk cozunurluklu kopyayi tasi)"
    }

    while ($true) {
        Write-Host ""
        Write-Host "Hangi islemleri yapmak istiyorsunuz? (birden fazlasini virgulle ayirarak secin, bos = hepsi)" -ForegroundColor Cyan
        Write-Host ""
        foreach ($secenek in $secenekler.GetEnumerator()) {
            Write-Host ("  {0}) {1}" -f $secenek.Key, $secenek.Value)
        }
        Write-Host ""
        $girdi = Read-Host "Seciminiz (orn: 1,3,4) [Enter = hepsi]"

        if ([string]::IsNullOrWhiteSpace($girdi)) {
            return @(1, 2, 3, 4, 5, 6)
        }

        $tokenlar = $girdi -split ',' | ForEach-Object { $_.Trim() } | Where-Object { $_ -ne '' }
        $sayilar = New-Object System.Collections.Generic.List[int]
        $gecerli = $true

        foreach ($t in $tokenlar) {
            $n = 0
            if (-not [int]::TryParse($t, [ref]$n) -or $n -lt 1 -or $n -gt 6) {
                $gecerli = $false
                break
            }
            if (-not $sayilar.Contains($n)) { $sayilar.Add($n) }
        }

        if ($gecerli -and $sayilar.Count -gt 0) {
            return $sayilar
        }

        Write-Host "Lutfen 1-6 arasinda numaralari virgulle ayirarak girin (veya hepsi icin bos birakin)." -ForegroundColor Yellow
    }
}

$devamEt = $true
while ($devamEt) {

if ($GuiMode) {
    $yapDonustur       = [bool]$DoConvert
    $yapAaeSil         = [bool]$DeleteAae
    $yapCiftTasi       = [bool]$MoveExactDuplicates
    $yapLivePhotoTasi  = [bool]$MoveLivePhotoMov
    $yapVideoTasi      = [bool]$MoveOtherVideos
    $yapCozunurlukTasi = [bool]$MoveResolutionDuplicates
} else {
    $secilenler = Ask-Menu
    $yapDonustur      = $secilenler -contains 1
    $yapAaeSil        = $secilenler -contains 2
    $yapCiftTasi      = $secilenler -contains 3
    $yapLivePhotoTasi = $secilenler -contains 4
    $yapVideoTasi     = $secilenler -contains 5
    $yapCozunurlukTasi = $secilenler -contains 6
}

if ($yapDonustur -and -not $PreviewOnly) { Assert-Codec }

# --- WinRT (Windows Imaging) API hazirligi ---
Add-Type -AssemblyName System.Runtime.WindowsRuntime
$null = [Windows.Storage.StorageFile,Windows.Storage,ContentType=WindowsRuntime]
$null = [Windows.Storage.StorageFolder,Windows.Storage,ContentType=WindowsRuntime]
$null = [Windows.Graphics.Imaging.BitmapDecoder,Windows.Graphics.Imaging,ContentType=WindowsRuntime]
$null = [Windows.Graphics.Imaging.BitmapEncoder,Windows.Graphics.Imaging,ContentType=WindowsRuntime]
$null = [Windows.Storage.Streams.IRandomAccessStream,Windows.Storage.Streams,ContentType=WindowsRuntime]

# Bu script blogu paralel donusturme icin her runspace'de ayri ayri calistirilir,
# bu yuzden WinRT hazirligi ve yardimci fonksiyonlar kendi icinde tekrar tanimlanir.
$ConvertScriptBlock = {
    param($srcPath, $destPath, $mod, $kalite, $durdurDosyasi, $cozucuDir)

    if ($durdurDosyasi -and (Test-Path -LiteralPath $durdurDosyasi)) {
        return [PSCustomObject]@{ Success = $false; Stopped = $true; Error = "Durduruldu"; DateCopied = $false }
    }

    Add-Type -AssemblyName System.Runtime.WindowsRuntime
    $null = [Windows.Storage.StorageFile,Windows.Storage,ContentType=WindowsRuntime]
    $null = [Windows.Storage.StorageFolder,Windows.Storage,ContentType=WindowsRuntime]
    $null = [Windows.Graphics.Imaging.BitmapDecoder,Windows.Graphics.Imaging,ContentType=WindowsRuntime]
    $null = [Windows.Graphics.Imaging.BitmapEncoder,Windows.Graphics.Imaging,ContentType=WindowsRuntime]
    $null = [Windows.Storage.Streams.IRandomAccessStream,Windows.Storage.Streams,ContentType=WindowsRuntime]
    $null = [Windows.Graphics.Imaging.BitmapPropertySet,Windows.Graphics.Imaging,ContentType=WindowsRuntime]
    $null = [Windows.Graphics.Imaging.BitmapTypedValue,Windows.Graphics.Imaging,ContentType=WindowsRuntime]
    $null = [Windows.Foundation.PropertyType,Windows.Foundation,ContentType=WindowsRuntime]

    function Await($WinRtTask, $ResultType) {
        $asTaskGeneric = ([System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object { $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1' })[0]
        $asTask = $asTaskGeneric.MakeGenericMethod($ResultType)
        $netTask = $asTask.Invoke($null, @($WinRtTask))
        $netTask.Wait(-1) | Out-Null
        $netTask.Result
    }
    function AwaitAction($WinRtAction) {
        $asTask = ([System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object { $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncAction' })[0]
        $netTask = $asTask.Invoke($null, @($WinRtAction))
        $netTask.Wait(-1) | Out-Null
    }

    # Gomulu cozucuyle dosyayi acar. Dosya adi degil icerik verilir, cunku ImageMagick
    # addaki [ ] ve % karakterlerini yorumlar.
    function Open-Magick([string]$yol) {
        $img = New-Object ImageMagick.MagickImage
        try { $img.Read([System.IO.File]::ReadAllBytes($yol)) } catch { $img.Dispose(); throw }
        $img.AutoOrient()
        return $img
    }

    # EXIF cekim tarihi. $yerel: saat dilimi bilgisini hesaba katip bu bilgisayarin saatine cevirir.
    function Get-MagickTarih($img, [bool]$yerel) {
        $exif = $img.GetExifProfile()
        if (-not $exif) { return $null }
        $v = $exif.GetValue([ImageMagick.ExifTag]::DateTimeOriginal)
        if (-not $v) { return $null }
        $kultur = [Globalization.CultureInfo]::InvariantCulture
        $d = [DateTime]::MinValue
        if (-not [DateTime]::TryParseExact($v.Value.Trim([char]0, ' '), 'yyyy:MM:dd HH:mm:ss', $kultur, 'None', [ref]$d)) { return $null }
        $dilim = [TimeSpan]::Zero
        $o = $exif.GetValue([ImageMagick.ExifTag]::OffsetTimeOriginal)
        if (-not $yerel) { return New-Object DateTimeOffset $d, $dilim }
        if ($o -and $o.Value.Trim([char]0, ' ') -match '^([+-])(\d\d):(\d\d)$') {
            $dilim = New-Object TimeSpan ([int]$Matches[2]), ([int]$Matches[3]), 0
            if ($Matches[1] -eq '-') { $dilim = $dilim.Negate() }
            return (New-Object DateTimeOffset $d, $dilim).LocalDateTime
        }
        return $d
    }

    # Yarim kalmis JPG'leri yakalar: saglam bir JPG'nin sonunda FF D9 (bitis isareti) bulunur.
    # Bazi telefonlar isaretten sonra ek veri yazdigi icin son 64 KB'a bakilir.
    function Test-JpgSonu([string]$yol) {
        $fs = [System.IO.File]::Open($yol, 'Open', 'Read', 'ReadWrite')
        try {
            $n = [int][Math]::Min(65536, $fs.Length)
            if ($n -lt 4) { return $false }
            [void]$fs.Seek(-$n, 'End')
            $tampon = New-Object byte[] $n
            $okunan = 0
            while ($okunan -lt $n) {
                $k = $fs.Read($tampon, $okunan, $n - $okunan)
                if ($k -le 0) { break }
                $okunan += $k
            }
            return [BitConverter]::ToString($tampon, 0, $okunan).Contains('FF-D9')
        } finally { $fs.Dispose() }
    }

    # Karsilastirma icin 32x32'lik kucuk kopya, gercek boyut ve cekim tarihini okur.
    function Get-GorselOzet([string]$yol) {
        if ($cozucuDir) {
            $img = Open-Magick $yol
            try {
                $w = [int]$img.Width
                $h = [int]$img.Height
                $tarih = Get-MagickTarih $img $false
                $olcu = New-Object ImageMagick.MagickGeometry 32, 32
                $olcu.IgnoreAspectRatio = $true
                $img.Scale($olcu)
                [void]$img.TransformColorSpace([ImageMagick.ColorProfiles]::SRGB)
                $pikseller = $img.GetPixels()
                try { $px = $pikseller.ToByteArray("BGRA") } finally { $pikseller.Dispose() }
                return [PSCustomObject]@{ W = $w; H = $h; Px = $px; Tarih = $tarih }
            } finally { $img.Dispose() }
        }
        $akis = $null
        try {
            $dosya = Await ([Windows.Storage.StorageFile]::GetFileFromPathAsync($yol)) ([Windows.Storage.StorageFile])
            $akis  = Await ($dosya.OpenAsync([Windows.Storage.FileAccessMode]::Read)) ([Windows.Storage.Streams.IRandomAccessStream])
            $dec   = Await ([Windows.Graphics.Imaging.BitmapDecoder]::CreateAsync($akis)) ([Windows.Graphics.Imaging.BitmapDecoder])
            $tr = New-Object Windows.Graphics.Imaging.BitmapTransform
            $tr.ScaledWidth = 32
            $tr.ScaledHeight = 32
            $tr.InterpolationMode = [Windows.Graphics.Imaging.BitmapInterpolationMode]::Fant
            $px = Await ($dec.GetPixelDataAsync(
                    [Windows.Graphics.Imaging.BitmapPixelFormat]::Bgra8,
                    [Windows.Graphics.Imaging.BitmapAlphaMode]::Ignore,
                    $tr,
                    [Windows.Graphics.Imaging.ExifOrientationMode]::RespectExifOrientation,
                    [Windows.Graphics.Imaging.ColorManagementMode]::ColorManageToSRgb
                )) ([Windows.Graphics.Imaging.PixelDataProvider])
            $tarih = $null
            try {
                $istek = New-Object System.Collections.Generic.List[string]
                $istek.Add("System.Photo.DateTaken")
                $bulunan = Await ($dec.BitmapProperties.GetPropertiesAsync($istek)) ([Windows.Graphics.Imaging.BitmapPropertySet])
                foreach ($kv in $bulunan) { $tarih = [DateTimeOffset]$kv.Value.Value }
            } catch { }
            [PSCustomObject]@{ W = [int]$dec.OrientedPixelWidth; H = [int]$dec.OrientedPixelHeight; Px = $px.DetachPixelData(); Tarih = $tarih }
        } finally { if ($akis) { $akis.Dispose() } }
    }

    # HEIC silinmeden once: yanindaki ayni adli JPG gercekten bu fotografin tam ve saglam kopyasi mi?
    # Degilse nedenini, uygunsa $null dondurur. Emin olunamayan her durumda HEIC korunur.
    function Get-EslesmemeNedeni([string]$heic, [string]$jpg) {
        if (-not (Test-JpgSonu $jpg)) { return "JPG yarim kalmis veya bozuk" }
        $a = Get-GorselOzet $heic
        $b = Get-GorselOzet $jpg
        if ($b.W -lt $a.W -or $b.H -lt $a.H) { return "JPG daha dusuk cozunurluklu" }
        if ($a.Tarih -and -not $b.Tarih) { return "JPG'de cekim tarihi yok" }
        if ($a.Tarih -and [Math]::Abs(($a.Tarih - $b.Tarih).TotalSeconds) -gt 2) { return "cekim tarihleri farkli" }
        $toplamFark = 0.0
        $cokFarkli = 0
        for ($i = 0; $i -lt $a.Px.Length; $i += 4) {
            $fark = [Math]::Abs(0.114 * ($a.Px[$i] - $b.Px[$i]) + 0.587 * ($a.Px[$i + 1] - $b.Px[$i + 1]) + 0.299 * ($a.Px[$i + 2] - $b.Px[$i + 2]))
            $toplamFark += $fark
            if ($fark -gt 40) { $cokFarkli++ }
        }
        if (($toplamFark / 1024) -gt 10 -or $cokFarkli -gt 10) { return "goruntu farkli" }
        return $null
    }

    function Convert-HeicToJpg([string]$srcPath, [string]$destPath) {
        $destDir  = Split-Path -Parent $destPath
        # Once gecici ada yazilir, ancak saglam oldugu gorulunce asil adini alir. Boylece islem
        # yarida kesilse bile ortada "donusturulmus" gibi gorunen bozuk bir JPG kalmaz.
        $destName = "HEIC_" + [Guid]::NewGuid().ToString("N") + ".heictmp"
        $geciciYol = Join-Path $destDir $destName
        $srcStream  = $null
        $destStream = $null
        $tamamlandi = $false

        try {
          if ($cozucuDir) {
            # EXIF (tarih, konum, kamera, lens...) goruntuyle birlikte tasinir. Yon bilgisi, pikseller
            # donduruldugu icin AutoOrient tarafindan "normal"e cekilir. Renkler sRGB'ye cevrilir.
            $img = Open-Magick $srcPath
            try {
                $beklenenW = $img.Width
                $beklenenH = $img.Height
                $cekimTarihi = Get-MagickTarih $img $true
                [void]$img.TransformColorSpace([ImageMagick.ColorProfiles]::SRGB)
                $img.Quality = $kalite
                $img.Settings.SetDefine([ImageMagick.MagickFormat]::Jpeg, "sampling-factor", "4:2:0")
                [System.IO.File]::WriteAllBytes($geciciYol, $img.ToByteArray([ImageMagick.MagickFormat]::Jpeg))
            } finally { $img.Dispose() }
          } else {
            $file       = Await ([Windows.Storage.StorageFile]::GetFileFromPathAsync($srcPath)) ([Windows.Storage.StorageFile])
            $srcStream  = Await ($file.OpenAsync([Windows.Storage.FileAccessMode]::Read)) ([Windows.Storage.Streams.IRandomAccessStream])
            $decoder    = Await ([Windows.Graphics.Imaging.BitmapDecoder]::CreateAsync($srcStream)) ([Windows.Graphics.Imaging.BitmapDecoder])

            # iPhone fotograflari genis renk uzayinda (Display P3) kaydedilir; JPG'ye renk profili
            # tasinmadigi icin pikseller sRGB'ye cevrilir, aksi halde renkler soluk gorunur.
            $transform  = New-Object Windows.Graphics.Imaging.BitmapTransform
            $pixelData  = Await ($decoder.GetPixelDataAsync(
                            $decoder.BitmapPixelFormat,
                            $decoder.BitmapAlphaMode,
                            $transform,
                            [Windows.Graphics.Imaging.ExifOrientationMode]::RespectExifOrientation,
                            [Windows.Graphics.Imaging.ColorManagementMode]::ColorManageToSRgb
                          )) ([Windows.Graphics.Imaging.PixelDataProvider])

            # Cekim tarihi, konum, kamera bilgisi gibi meta verileri oku. SetPixelData yalnizca
            # pikselleri yazar; bunlar ayrica kopyalanmazsa JPG'de kaybolur. Orientation kasitli
            # olarak listede yok: pikseller zaten RespectExifOrientation ile donduruldu.
            # Her ozellik tek tek okunur/yazilir, cunku desteklenmeyen tek bir ozellik tum
            # toplu islemi basarisiz kilar.
            $metaAdlari = @(
                "System.Photo.DateTaken", "System.Photo.CameraManufacturer", "System.Photo.CameraModel",
                "System.Photo.LensManufacturer", "System.Photo.LensModel",
                "System.Photo.FNumber", "System.Photo.ExposureTime", "System.Photo.ISOSpeed",
                "System.Photo.FocalLength", "System.Photo.FocalLengthInFilm", "System.Photo.Flash",
                "System.Photo.ExposureBias", "System.Photo.WhiteBalance", "System.ApplicationName"
            )
            $metaVeriler = New-Object System.Collections.Generic.List[object]
            foreach ($ad in $metaAdlari) {
                try {
                    $istek = New-Object System.Collections.Generic.List[string]
                    $istek.Add($ad)
                    $bulunan = Await ($decoder.BitmapProperties.GetPropertiesAsync($istek)) ([Windows.Graphics.Imaging.BitmapPropertySet])
                    foreach ($kv in $bulunan) { $metaVeriler.Add($kv) }
                } catch { }
            }

            # GPS ayri: WinRT "System.GPS.Latitude/Longitude" (dizi tipli) ozelliklerini hic okuyamiyor,
            # bu yuzden konum bilgisi ham EXIF GPS etiketleri (0-31) olarak HEIC'teki "/ifd/gps" yolundan
            # okunup JPG'deki "/app1/ifd/gps" yoluna birebir kopyalanir (deger bicimi iki tarafta ayni).
            for ($etiket = 0; $etiket -le 31; $etiket++) {
                try {
                    $istek = New-Object System.Collections.Generic.List[string]
                    $istek.Add("/ifd/gps/{ushort=$etiket}")
                    $bulunan = Await ($decoder.BitmapProperties.GetPropertiesAsync($istek)) ([Windows.Graphics.Imaging.BitmapPropertySet])
                    foreach ($kv in $bulunan) {
                        $metaVeriler.Add((New-Object 'System.Collections.Generic.KeyValuePair[string,Windows.Graphics.Imaging.BitmapTypedValue]' "/app1/ifd/gps/{ushort=$etiket}", $kv.Value))
                    }
                } catch { }
            }

            $destFolder = Await ([Windows.Storage.StorageFolder]::GetFolderFromPathAsync($destDir)) ([Windows.Storage.StorageFolder])
            $destFile   = Await ($destFolder.CreateFileAsync($destName, [Windows.Storage.CreationCollisionOption]::ReplaceExisting)) ([Windows.Storage.StorageFile])
            $destStream = Await ($destFile.OpenAsync([Windows.Storage.FileAccessMode]::ReadWrite)) ([Windows.Storage.Streams.IRandomAccessStream])

            $kodlamaAyari = New-Object 'System.Collections.Generic.List[System.Collections.Generic.KeyValuePair[string,Windows.Graphics.Imaging.BitmapTypedValue]]'
            $kaliteDegeri = New-Object Windows.Graphics.Imaging.BitmapTypedValue ([single]($kalite / 100.0)), ([Windows.Foundation.PropertyType]::Single)
            $kodlamaAyari.Add((New-Object 'System.Collections.Generic.KeyValuePair[string,Windows.Graphics.Imaging.BitmapTypedValue]' "ImageQuality", $kaliteDegeri))
            $encoder = Await ([Windows.Graphics.Imaging.BitmapEncoder]::CreateAsync([Windows.Graphics.Imaging.BitmapEncoder]::JpegEncoderId, $destStream, $kodlamaAyari)) ([Windows.Graphics.Imaging.BitmapEncoder])
            $bytes = $pixelData.DetachPixelData()
            $encoder.SetPixelData($decoder.BitmapPixelFormat, $decoder.BitmapAlphaMode, [uint32]$decoder.OrientedPixelWidth, [uint32]$decoder.OrientedPixelHeight, $decoder.DpiX, $decoder.DpiY, $bytes)

            $cekimTarihi = $null
            foreach ($kv in $metaVeriler) {
                try {
                    $tekli = New-Object 'System.Collections.Generic.List[System.Collections.Generic.KeyValuePair[string,Windows.Graphics.Imaging.BitmapTypedValue]]'
                    $tekli.Add($kv)
                    AwaitAction ($encoder.BitmapProperties.SetPropertiesAsync($tekli))
                } catch { }
                if ($kv.Key -eq "System.Photo.DateTaken") {
                    try { $cekimTarihi = ([DateTimeOffset]$kv.Value.Value).LocalDateTime } catch { }
                }
            }
            AwaitAction ($encoder.FlushAsync())
            $beklenenW = $decoder.OrientedPixelWidth
            $beklenenH = $decoder.OrientedPixelHeight
            $destStream.Dispose()
            $destStream = $null
          }

            $ozet = Get-GorselOzet $geciciYol
            if ($ozet.W -ne $beklenenW -or $ozet.H -ne $beklenenH -or -not (Test-JpgSonu $geciciYol)) {
                throw "Yazilan JPG dogrulanamadi"
            }

            # Dosya tarihini fotografin cekildigi ana ayarla (yoksa HEIC'in kendi tarihini kopyala),
            # boylece galeri uygulamalari fotografi dogru tarihe siralar.
            $kaynak = Get-Item -LiteralPath $srcPath
            $dosyaTarihi = if ($cekimTarihi) { $cekimTarihi } else { $kaynak.LastWriteTime }
            $hedef = Get-Item -LiteralPath $geciciYol
            $hedef.CreationTime  = $dosyaTarihi
            $hedef.LastWriteTime = $dosyaTarihi

            # Bos (0 bayt) kalinti varsa kaldir; File.Move dolu bir dosyanin ustune asla yazmaz.
            if ((Test-Path -LiteralPath $destPath) -and (Get-Item -LiteralPath $destPath).Length -eq 0) {
                [System.IO.File]::Delete($destPath)
            }
            [System.IO.File]::Move($geciciYol, $destPath)
            $tamamlandi = $true
        }
        finally {
            if ($destStream) { $destStream.Dispose() }
            if ($srcStream)  { $srcStream.Dispose() }
            if (-not $tamamlandi -and (Test-Path -LiteralPath $geciciYol)) {
                Remove-Item -LiteralPath $geciciYol -Force -ErrorAction SilentlyContinue
            }
        }

        return [bool]$cekimTarihi
    }

    try {
        if ($mod -eq 'dogrula') {
            $neden = Get-EslesmemeNedeni $srcPath $destPath
            return [PSCustomObject]@{ Success = (-not $neden); Stopped = $false; Error = $neden; DateCopied = $false }
        }
        $tarihKopyalandi = Convert-HeicToJpg -srcPath $srcPath -destPath $destPath
        [PSCustomObject]@{ Success = $true; Stopped = $false; Error = $null; DateCopied = $tarihKopyalandi }
    }
    catch {
        [PSCustomObject]@{ Success = $false; Stopped = $false; Error = $_.Exception.GetBaseException().Message; DateCopied = $false }
    }
}

# $liste ({File, Dest}) icin $ConvertScriptBlock'u paralel calistirir; her sonucta $geriCagri
# (sira, toplam, oge, sonuc) cagrilir.
function Invoke-Paralel($liste, [string]$mod, [string]$durum, [scriptblock]$geriCagri) {
    $maxThrottle = [Math]::Max(1, [Math]::Min(4, [Environment]::ProcessorCount))
    $pool = [runspacefactory]::CreateRunspacePool(1, $maxThrottle)
    # MTA olmali: STA'da WinRT meta veri cagrilari (GetPropertiesAsync/SetPropertiesAsync)
    # .Wait() ile beklenirken kilitlenip donusturme sonsuza kadar takiliyor.
    $pool.ApartmentState = 'MTA'
    $pool.Open()
    try {
        $jobs = New-Object System.Collections.Generic.List[object]
        foreach ($item in $liste) {
            $ps = [powershell]::Create()
            $ps.RunspacePool = $pool
            [void]$ps.AddScript($ConvertScriptBlock).AddArgument($item.File.FullName).AddArgument($item.Dest).AddArgument($mod).AddArgument($JpegQuality).AddArgument($CancelFile).AddArgument($DecoderDir)
            $jobs.Add([PSCustomObject]@{ Pipe = $ps; Handle = $ps.BeginInvoke(); Item = $item })
        }
        Write-GuiProgress 0 $jobs.Count $durum
        $i = 0
        foreach ($job in $jobs) {
            $i++
            try {
                $sonuc = $job.Pipe.EndInvoke($job.Handle) | Select-Object -Last 1
                if (-not $sonuc) {
                    $mesaj = ($job.Pipe.Streams.Error | ForEach-Object { $_.ToString() }) -join "; "
                    if (-not $mesaj) { $mesaj = "Bilinmeyen hata" }
                    $sonuc = [PSCustomObject]@{ Success = $false; Stopped = $false; Error = $mesaj; DateCopied = $false }
                }
            }
            catch {
                $sonuc = [PSCustomObject]@{ Success = $false; Stopped = $false; Error = $_.Exception.Message; DateCopied = $false }
            }
            finally { $job.Pipe.Dispose() }
            if ($sonuc.Stopped) { continue }
            & $geriCagri $i $jobs.Count $job.Item $sonuc
            Write-GuiProgress $i $jobs.Count "$durum $i / $($jobs.Count)  $($job.Item.File.Name)"
        }
    }
    finally {
        $pool.Close()
        $pool.Dispose()
    }
}

# --- Silme: dosyalar kalici silinmez, Geri Donusum Kutusu'na gonderilir ---
# Pack: SHFILEOPSTRUCT 32 bit Windows'ta 1, 64 bit'te 8 hizalidir.
$pack = if ([IntPtr]::Size -eq 8) { 8 } else { 1 }
if (-not ('HeicDonustur.GeriDonusum' -as [type])) {
    Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
namespace HeicDonustur {
    public static class GeriDonusum {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = $pack)]
        struct SHFILEOPSTRUCT {
            public IntPtr hwnd; public uint wFunc; public string pFrom; public string pTo; public ushort fFlags;
            [MarshalAs(UnmanagedType.Bool)] public bool fAnyOperationsAborted;
            public IntPtr hNameMappings; public string lpszProgressTitle;
        }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHFileOperation(ref SHFILEOPSTRUCT op);
        public static bool Gonder(string yol) {
            SHFILEOPSTRUCT op = new SHFILEOPSTRUCT();
            op.wFunc = 3;                                  // FO_DELETE
            op.pFrom = yol + "\0\0";
            op.fFlags = 0x0040 | 0x0010 | 0x0004 | 0x0400; // ALLOWUNDO, NOCONFIRMATION, SILENT, NOERRORUI
            return SHFileOperation(ref op) == 0 && !op.fAnyOperationsAborted;
        }
    }
}
"@
}

# Ag surucusu ve USB bellekte (veya kutu kapatilmissa) Windows dosyayi sormadan KALICI siler.
# O durumda dosyalar bunun yerine $binFolder klasorune tasinir.
function Test-GeriDonusumVar {
    try {
        if ((New-Object System.IO.DriveInfo ([System.IO.Path]::GetPathRoot($root))).DriveType -ne 'Fixed') { return $false }
    } catch { return $false }
    $anahtar = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\BitBucket'
    $ayarlar = @(Get-ItemProperty -Path $anahtar, "$anahtar\Volume\*" -ErrorAction SilentlyContinue)
    foreach ($a in $ayarlar) { if ($a.NukeOnDelete -eq 1) { return $false } }
    return $true
}

# Windows 260 karakter civarindaki ve daha uzun yollari kutuya koyamaz, sormadan KALICI siler.
# Sinir klasor derinligine gore degistigi icin pay birakilir (248: Windows'un klasor yolu siniri).
$kutuYolSiniri = 248

# Dosyalari guvenli sekilde siler; gercekten silinebilenleri dondurur.
function Remove-Guvenli($dosyalar) {
    $uzunYollu = 0
    foreach ($f in $dosyalar) {
        if (Test-Durdur) { break }
        $boyut = $f.Length
        $ok = $false
        if ($PreviewOnly) {
            [void]$islenmis.Add($f.FullName)
            $ok = $true
        } elseif ($kutuVar -and $f.FullName.Length -lt $kutuYolSiniri) {
            $ok = [HeicDonustur.GeriDonusum]::Gonder($f.FullName) -and -not (Test-Path -LiteralPath $f.FullName)
            if (-not $ok) { Write-Log "HATA (silinemedi): $($f.Name)" Red }
        } else {
            if (-not (Test-Path -LiteralPath $binFolder)) { New-Item -ItemType Directory -Path $binFolder | Out-Null }
            $ok = Move-ToFolder -f $f -folder $binFolder
            if ($ok -and $kutuVar) { $uzunYollu++ }
        }
        if ($ok) { $sayim.binbytes += $boyut; $f } else { $sayim.delfailed++ }
    }
    if ($uzunYollu -gt 0) {
        Write-Log "Not: Yolu cok uzun olan $uzunYollu dosya Geri Donusum Kutusu'na sigmadigi icin 'Silinecek_Dosyalar' klasorune tasindi." Yellow
    }
}

# Hedef klasorde kullanilacak uzantisiz adi secer. Ayni klasorden gelen ayni adli dosyalar (foto ve
# Live Photo videosu) hep ayni adi alir; baska bir fotografin adi ise alinmaz, yoksa video yanlis
# fotografla eslesir.
function Get-HedefKok([System.IO.FileInfo]$f, [string]$folder) {
    $kok = [System.IO.Path]::GetFileNameWithoutExtension($f.Name)
    $anahtar = "$folder|$($f.DirectoryName)|$kok"
    $onceki = $null
    if ($hedefKokleri.TryGetValue($anahtar, [ref]$onceki) -and -not (Test-Path -LiteralPath (Join-Path $folder ($onceki + $f.Extension)))) {
        return $onceki
    }
    $uzantilar = @($f.Extension, ".jpg", ".jpeg", ".png", ".heic", ".mov")
    $aday = $kok
    $sayac = 1
    while (@($uzantilar | Where-Object { Test-Path -LiteralPath (Join-Path $folder ($aday + $_)) }).Count -gt 0) {
        $aday = "{0}_{1}" -f $kok, $sayac
        $sayac++
    }
    $hedefKokleri[$anahtar] = $aday
    return $aday
}

function Move-ToFolder([System.IO.FileInfo]$f, [string]$folder) {
    if ($PreviewOnly) { [void]$islenmis.Add($f.FullName); return $true }
    $hedefYol = Join-Path $folder ((Get-HedefKok $f $folder) + $f.Extension)
    try {
        Move-Item -LiteralPath $f.FullName -Destination $hedefYol -ErrorAction Stop
        return $true
    }
    catch {
        Write-Log "HATA (tasinamadi): $($f.Name) - $($_.Exception.Message)" Red
        return $false
    }
}

function Ask-YesNo($soru) {
    while ($true) {
        $cevap = Read-Host "$soru (E/H)"
        if ($cevap -match '^[EeYy]') { return $true }
        if ($cevap -match '^[HhNn]') { return $false }
        Write-Host "Lutfen E ya da H yazin." -ForegroundColor Yellow
    }
}

# Bir foto/video dosyasinin ayni klasordeki esleşen Live Photo videosunu (.MOV) bulur.
# GetFiles diskteki gercek adi dondurur (orn. IMG_0001.MOV); Get-Item ise aranan yazimi
# kullandigi icin tasima sirasinda uzantinin harfleri degisiyordu.
function Get-PairedMov([System.IO.FileInfo]$imgFile) {
    $movAdi = [System.IO.Path]::GetFileNameWithoutExtension($imgFile.Name) + ".mov"
    $bulunan = $imgFile.Directory.GetFiles($movAdi)
    if ($bulunan.Count -gt 0) { return $bulunan[0] }
    return $null
}

# Bir video dosyasinin ayni klasorde, ayni isimde eslesen bir fotografi (Live Photo kaynagi) var mi?
function Test-LivePhotoMov([System.IO.FileInfo]$movFile) {
    # Windows dosya sistemi buyuk/kucuk harf duyarsiz oldugu icin ".heic" yolu ".HEIC" dosyasini da bulur.
    # (Burada ToUpper() kullanmayin: Turkce sistemde ".heic".ToUpper() noktali buyuk I ile ".HEIC" olmaz.)
    $imgUzantilari = @(".jpg", ".jpeg", ".png", ".heic")
    foreach ($ext in $imgUzantilari) {
        $imgPath = [System.IO.Path]::ChangeExtension($movFile.FullName, $ext)
        if ((Test-Path -LiteralPath $imgPath) -and -not $islenmis.Contains($imgPath)) { return $true }
    }
    return $false
}

# Calisilan klasordeki (alt klasorler dahil) dosyalari uzantiya gore bulur; $ExcludeFolders
# altindaki dosyalar haric tutulur.
# - "-Path" yerine "-LiteralPath": klasor adinda [ ] varsa (orn. "Yedek [2023]") -Path bunlari
#   joker karakter sayip hicbir dosya bulamiyor. Ayni sebeple klasor haric tutma da -like ile
#   degil StartsWith ile yapiliyor.
# - "-Include" kullanilmiyor: -LiteralPath ile birlikte sessizce yok sayiliyor. Ayrica Turkce
#   sistemde "*.heic" filtresi "IMG_0001.HEIC"i eslestirmiyor (Turkce I sorunu); bu yuzden
#   uzantilar ToLowerInvariant ile kucuk harfe cevrilip oyle karsilastiriliyor.
function Get-FilesByExtension([string[]]$Extensions, [string[]]$ExcludeFolders = @()) {
    $uzantilar = @($Extensions | ForEach-Object { $_.ToLowerInvariant() })
    Get-ChildItem -LiteralPath $root -Recurse -File -ErrorAction SilentlyContinue | Where-Object {
        $dosya = $_
        if ($uzantilar -notcontains $dosya.Extension.ToLowerInvariant()) { return $false }
        if ($islenmis.Contains($dosya.FullName)) { return $false }
        foreach ($klasor in (@($ExcludeFolders) + $binFolder)) {
            if ($dosya.FullName.StartsWith($klasor + '\', [StringComparison]::OrdinalIgnoreCase)) { return $false }
        }
        return $true
    }
}

$duplicatesFolder    = Join-Path $root "Ciftlenen_Resimler"
$livePhotoFolder     = Join-Path $root "LivePhoto_Videolari"
$videosFolder        = Join-Path $root "Videolar"
$resolutionDupFolder = Join-Path $root "Dusuk_Cozunurluklu_Kopyalar"
$binFolder           = Join-Path $root "Silinecek_Dosyalar"

$kutuVar = Test-GeriDonusumVar
$silmeYeri = if ($kutuVar) { "Geri Donusum Kutusu'na gonderildi" } else { "'Silinecek_Dosyalar' klasorune tasindi" }
# Onizlemede hicbir dosyaya dokunulmaz; "tasinmis/silinmis sayilan" dosyalar burada tutulur ki
# sonraki adimlar onlari yeniden saymasin.
$islenmis = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
$hedefKokleri = New-Object 'System.Collections.Generic.Dictionary[string,string]' ([StringComparer]::OrdinalIgnoreCase)
$sayim = @{ convert = 0; existing = 0; failed = 0; kept = 0; delheic = 0; delmov = 0; delaae = 0; delfailed = 0
            dupes = 0; live = 0; videos = 0; resdup = 0; rescandidates = 0; binbytes = [long]0 }

$silAae = $false
if ($yapAaeSil) {
    $silAae = if ($GuiMode) { $true } else { Ask-YesNo "AAE dosyalari (duzenleme/efekt bilgisi) silinsin mi? (geri alinabilir)" }
}

if ($yapDonustur) {
    Write-Log ""
    Write-Log "HEIC dosyalari araniyor (alt klasorler dahil)..." Cyan
    # Onceki calistirma zorla kapatildiysa kalan gecici dosyalar (bu programin kendi adlandirmasi)
    if (-not $PreviewOnly) {
        Get-FilesByExtension @(".heictmp") | Where-Object { $_.Name -match '^HEIC_[0-9a-f]{32}\.heictmp$' } |
            Remove-Item -Force -ErrorAction SilentlyContinue
    }
    $heicFiles = @(Get-FilesByExtension @(".heic") @($duplicatesFolder, $resolutionDupFolder))
    $toplam = $heicFiles.Count
    Write-Log "$toplam adet HEIC dosyasi bulundu."
    Write-Log ""

    if ($toplam -eq 0) {
        Write-Log "Donusturulecek HEIC dosyasi yok." Yellow
    } else {
        $donusturulecekler = New-Object System.Collections.Generic.List[object]
        $atlanmisAmaVar = New-Object System.Collections.Generic.List[object]
        foreach ($f in $heicFiles) {
            $hedef = [System.IO.Path]::ChangeExtension($f.FullName, ".jpg")
            if ((Test-Path -LiteralPath $hedef) -and (Get-Item -LiteralPath $hedef).Length -gt 0) {
                Write-Log "Atlandi (zaten var): $($f.Name)" DarkYellow
                $atlanmisAmaVar.Add([PSCustomObject]@{ File = $f; Dest = $hedef })
            } else {
                $donusturulecekler.Add([PSCustomObject]@{ File = $f; Dest = $hedef })
            }
        }

        $basarili = New-Object System.Collections.Generic.List[System.IO.FileInfo]
        $durumu = @{ tarihsiz = 0 }
        $sayim.existing = $atlanmisAmaVar.Count

        if ($PreviewOnly) {
            $sayim.convert = $donusturulecekler.Count
            if ($DeleteHeic) {
                $sayim.delheic = $toplam
                if ($DeletePairedMov) {
                    $sayim.delmov = @(Remove-Guvenli @($heicFiles | ForEach-Object { Get-PairedMov $_ } | Where-Object { $_ })).Count
                }
            }
        } else {
            if ($donusturulecekler.Count -gt 0) {
                Write-Log "$($donusturulecekler.Count) dosya donusturulecek (JPEG kalitesi: %$JpegQuality)." Cyan
                Invoke-Paralel $donusturulecekler 'donustur' "Donusturuluyor:" {
                    param($i, $n, $oge, $sonuc)
                    if ($sonuc.Success) {
                        Write-Log "[$i/$n] OK: $($oge.File.Name) -> $(Split-Path -Leaf $oge.Dest)" Green
                        $basarili.Add($oge.File)
                        if (-not $sonuc.DateCopied) { $durumu.tarihsiz++ }
                    } else {
                        $sayim.failed++
                        Write-Log "[$i/$n] HATA: $($oge.File.Name) - $($sonuc.Error)" Red
                    }
                }
            }
            $sayim.convert = $basarili.Count

            Write-Log ""
            Write-Log "Donusturme tamamlandi. Basarili: $($basarili.Count)  Hatali: $($sayim.failed)" Cyan
            if ($durumu.tarihsiz -gt 0) {
                Write-Log "Not: $($durumu.tarihsiz) dosyada cekim tarihi bilgisi bulunamadi; bu JPG'lerin dosya tarihi HEIC dosyasinin tarihinden alindi." Yellow
            }
            if ($sayim.failed -gt 0 -and -not $DecoderDir) {
                Write-Log "Not: Hatali dosyalar icin Windows'ta 'HEIF Image Extensions' ve 'HEVC Video Extensions' uygulamalarinin (Microsoft Store) kurulu oldugundan emin olun." Yellow
            }

            # JPG'si onceden var olan HEIC'ler ancak JPG'nin ayni fotograf oldugu dogrulanirsa silinebilir.
            $dogrulanan = New-Object System.Collections.Generic.List[System.IO.FileInfo]
            if ($atlanmisAmaVar.Count -gt 0 -and ($DeleteHeic -or -not $GuiMode) -and -not (Test-Durdur)) {
                Write-Log "Onceden var olan $($atlanmisAmaVar.Count) JPG, HEIC'leriyle karsilastiriliyor..." Cyan
                Invoke-Paralel $atlanmisAmaVar 'dogrula' "Karsilastiriliyor:" {
                    param($i, $n, $oge, $sonuc)
                    if ($sonuc.Success) { $dogrulanan.Add($oge.File) }
                    else {
                        $sayim.kept++
                        Write-Log "HEIC korunacak: $($oge.File.Name) - $($sonuc.Error)" DarkYellow
                    }
                }
            }

            $silinebilecekler = @($basarili) + @($dogrulanan)
            if ($silinebilecekler.Count -gt 0 -and -not (Test-Durdur)) {
                if (-not $GuiMode) { Write-Host "" }
                $silHeic = if ($GuiMode) { [bool]$DeleteHeic } else { Ask-YesNo "JPG'si hazir olan $($silinebilecekler.Count) adet HEIC dosyasi silinsin mi? (geri alinabilir)" }
                if ($silHeic) {
                    $silinen = @(Remove-Guvenli $silinebilecekler)
                    $sayim.delheic = $silinen.Count
                    Write-Log "$($silinen.Count) adet HEIC dosyasi $silmeYeri." Green

                    $pairedMovs = @($silinen | ForEach-Object { Get-PairedMov $_ } | Where-Object { $_ })
                    if ($pairedMovs.Count -gt 0) {
                        if (-not $GuiMode) { Write-Host "" }
                        $silMov = if ($GuiMode) { [bool]$DeletePairedMov } else { Ask-YesNo "Silinen HEIC dosyalarina ait $($pairedMovs.Count) adet Live Photo videosu (.MOV) bulundu. Bunlar da silinsin mi?" }
                        if ($silMov) {
                            $sayim.delmov = @(Remove-Guvenli $pairedMovs).Count
                            Write-Log "$($sayim.delmov) adet MOV dosyasi $silmeYeri." Green
                        } else {
                            Write-Log "MOV dosyalari silinmedi." Yellow
                        }
                    }
                } else {
                    Write-Log "HEIC dosyalari silinmedi." Yellow
                }
            }
        }
    }
}

if ($silAae -and -not (Test-Durdur)) {
    Write-Log ""
    $aaeFiles = @(Get-FilesByExtension @(".aae"))
    if ($aaeFiles.Count -gt 0) {
        $sayim.delaae = @(Remove-Guvenli $aaeFiles).Count
        Write-Log "$($sayim.delaae) adet AAE dosyasi $silmeYeri." Green
    } else {
        Write-Log "Silinecek AAE dosyasi bulunamadi." Yellow
    }
}

if (-not $GuiMode) { Write-Host "" }
$tasiCift = $false
if ($yapCiftTasi) {
    $tasiCift = if ($GuiMode) { $true } else { Ask-YesNo "Ciftlenen (icerigi ayni olan) resimler 'Ciftlenen_Resimler' klasorune tasinsin mi?" }
}
if ($tasiCift -and -not (Test-Durdur)) {
    Write-Log ""
    Write-Log "Resimler karsilastiriliyor (icerik/hash bazli)..." Cyan

    $resimler = @(Get-FilesByExtension @(".jpg", ".jpeg", ".png", ".heic") @($duplicatesFolder, $resolutionDupFolder))

    # 0 baytlik (bozuk) dosyalar birbirinin kopyasi sayilmaz.
    # Boyutu farkli iki dosyanin icerigi ayni olamaz; bu yuzden yalnizca boyutu baska bir
    # dosyayla ayni olanlarin hash'i hesaplanir (buyuk arsivlerde cok daha hizli).
    $adaylar = @($resimler | Where-Object { $_.Length -gt 0 } | Group-Object -Property Length | Where-Object { $_.Count -gt 1 } | ForEach-Object { $_.Group })
    $hashGruplari = @{}
    $sayac = 0
    foreach ($f in $adaylar) {
        if (Test-Durdur) { break }
        $sayac++
        if ($GuiMode) {
            Write-GuiProgress $sayac $adaylar.Count "Ciftlenen resimler araniyor: $sayac / $($adaylar.Count)  $($f.Name)"
        } else {
            Write-Progress -Activity "Ciftlenen resimler araniyor" -Status "$sayac / $($adaylar.Count)  $($f.Name)" -PercentComplete ($sayac * 100 / $adaylar.Count)
        }
        try { $hash = (Get-FileHash -LiteralPath $f.FullName -Algorithm SHA256 -ErrorAction Stop).Hash } catch { continue }
        if (-not $hashGruplari.ContainsKey($hash)) { $hashGruplari[$hash] = New-Object System.Collections.Generic.List[System.IO.FileInfo] }
        $hashGruplari[$hash].Add($f)
    }
    if (-not $GuiMode) { Write-Progress -Activity "Ciftlenen resimler araniyor" -Completed }
    # Durdurulduysa tasimaya hic baslanmaz
    if (Test-Durdur) { $hashGruplari.Clear() }
    $ciftGruplar = @($hashGruplari.Values | Where-Object { $_.Count -gt 1 })

    if ($ciftGruplar.Count -eq 0) {
        Write-Log "Ciftlenen resim bulunamadi." Yellow
    } else {
        if (-not $PreviewOnly -and -not (Test-Path -LiteralPath $duplicatesFolder)) {
            New-Item -ItemType Directory -Path $duplicatesFolder | Out-Null
        }

        $tasinan = 0
        $tasinanMov = 0
        foreach ($grup in $ciftGruplar) {
            # ilk dosya oldugu yerde kalir, digerleri tasinir
            $tutulacak = $grup | Sort-Object FullName | Select-Object -First 1
            $tasinacaklar = $grup | Where-Object { $_.FullName -ne $tutulacak.FullName }

            foreach ($f in $tasinacaklar) {
                if (Test-Durdur) { break }
                $pairedMov = Get-PairedMov $f
                if (Move-ToFolder -f $f -folder $duplicatesFolder) {
                    $tasinan++
                    if ($pairedMov -and -not (Test-LivePhotoMov $pairedMov)) {
                        if (Move-ToFolder -f $pairedMov -folder $duplicatesFolder) {
                            $tasinanMov++
                        }
                    }
                }
            }
        }
        $sayim.dupes = $tasinan
        Write-Log "$tasinan adet ciftlenen resim '$duplicatesFolder' klasorune tasindi." Green
        if ($tasinanMov -gt 0) {
            Write-Log "Bunlarla eslesen $tasinanMov adet Live Photo videosu (.MOV) da ayni klasore tasindi." Green
        }
    }
}

if (-not $GuiMode) { Write-Host "" }
$tasinanLivePhotoYollari = New-Object System.Collections.Generic.List[string]
$tasiLivePhoto = $false
if ($yapLivePhotoTasi) {
    $tasiLivePhoto = if ($GuiMode) { $true } else { Ask-YesNo "Fotograflarla eslesen Live Photo videolari (.MOV) 'LivePhoto_Videolari' klasorune tasinsin mi?" }
}

if ($tasiLivePhoto -and -not (Test-Durdur)) {
    Write-Log ""
    Write-Log "Live Photo videolari araniyor..." Cyan

    $movDosyalari = @(Get-FilesByExtension @(".mov") @($duplicatesFolder, $livePhotoFolder, $videosFolder, $resolutionDupFolder))
    $livePhotoMovlari = @($movDosyalari | Where-Object { Test-LivePhotoMov $_ })

    if ($livePhotoMovlari.Count -eq 0) {
        Write-Log "Live Photo videosu bulunamadi." Yellow
    } else {
        if (-not $PreviewOnly -and -not (Test-Path -LiteralPath $livePhotoFolder)) {
            New-Item -ItemType Directory -Path $livePhotoFolder | Out-Null
        }
        $tasinanLivePhoto = 0
        foreach ($f in $livePhotoMovlari) {
            if (Test-Durdur) { break }
            if (Move-ToFolder -f $f -folder $livePhotoFolder) {
                $tasinanLivePhotoYollari.Add($f.FullName)
                $tasinanLivePhoto++
            }
        }
        $sayim.live = $tasinanLivePhoto
        Write-Log "$tasinanLivePhoto adet Live Photo videosu '$livePhotoFolder' klasorune tasindi." Green
    }
}

if (-not $GuiMode) { Write-Host "" }
$tasiVideo = $false
if ($yapVideoTasi) {
    $tasiVideo = if ($GuiMode) { $true } else { Ask-YesNo "Diger video dosyalari (.mp4, .mov, .avi, .mkv, .wmv, .m4v, .3gp) 'Videolar' klasorune tasinsin mi?" }
}
if ($tasiVideo -and -not (Test-Durdur)) {
    Write-Log ""
    Write-Log "Video dosyalari araniyor..." Cyan

    $videoUzantilari = @(".mp4", ".mov", ".avi", ".mkv", ".wmv", ".m4v", ".3gp")
    $videoDosyalari = @(Get-FilesByExtension $videoUzantilari @($duplicatesFolder, $livePhotoFolder, $videosFolder, $resolutionDupFolder) |
                        Where-Object {
                            if ($tasinanLivePhotoYollari -contains $_.FullName) { return $false }
                            if ($_.Extension.ToLowerInvariant() -eq ".mov" -and (Test-LivePhotoMov $_)) { return $false }
                            return $true
                        })

    if ($videoDosyalari.Count -eq 0) {
        Write-Log "Tasinacak video dosyasi bulunamadi." Yellow
    } else {
        if (-not $PreviewOnly -and -not (Test-Path -LiteralPath $videosFolder)) {
            New-Item -ItemType Directory -Path $videosFolder | Out-Null
        }
        $tasinanVideo = 0
        foreach ($f in $videoDosyalari) {
            if (Test-Durdur) { break }
            if (Move-ToFolder -f $f -folder $videosFolder) {
                $tasinanVideo++
            }
        }
        $sayim.videos = $tasinanVideo
        Write-Log "$tasinanVideo adet video dosyasi '$videosFolder' klasorune tasindi." Green
    }
}

if (-not $GuiMode) { Write-Host "" }
$tasiCozunurluk = $false
if ($yapCozunurlukTasi) {
    $tasiCozunurluk = if ($GuiMode) { $true } else { Ask-YesNo "Farkli cozunurlukte kaydedilmis ayni fotograflar bulunup dusuk cozunurluklu kopyalari 'Dusuk_Cozunurluklu_Kopyalar' klasorune tasinsin mi?" }
}
if ($tasiCozunurluk -and -not (Test-Durdur)) {
    Write-Log ""
    Write-Log "Fotograflar isim+gorsel benzerligine gore karsilastiriliyor..." Cyan

    $hammingEsigi = 6

    # .heic burada kasitli olarak haric tutuluyor: bu karsilastirma System.Drawing.Bitmap (GDI+)
    # kullaniyor ve GDI+ ham HEIC dosyalarini acamiyor (secenek 1'deki donusturme ise WinRT
    # BitmapDecoder API'sini kullandigi icin HEIC'i acabiliyor). HEIC dosyalarinin bu adimda
    # dikkate alinabilmesi icin once secenek 1 ile JPEG'e donusturulmesi gerekir.
    $adayResimler = @(Get-FilesByExtension @(".jpg", ".jpeg", ".png") @($duplicatesFolder, $resolutionDupFolder))

    $anahtarGruplari = @{}
    foreach ($f in $adayResimler) {
        $anahtar = Get-ImgKey -FileName $f.Name
        if ($anahtar) {
            if (-not $anahtarGruplari.ContainsKey($anahtar)) { $anahtarGruplari[$anahtar] = New-Object System.Collections.Generic.List[object] }
            $anahtarGruplari[$anahtar].Add($f)
        }
    }

    $tasinanCozunurluk = 0
    $tasinanCozunurlukMov = 0
    $okunamayan = 0

    $grupSayac = 0
    foreach ($anahtar in $anahtarGruplari.Keys) {
        if (Test-Durdur) { break }
        $grupSayac++
        if ($GuiMode) {
            Write-GuiProgress $grupSayac $anahtarGruplari.Count "Farkli cozunurlukte fotograflar araniyor: $grupSayac / $($anahtarGruplari.Count)  $anahtar"
        } else {
            Write-Progress -Activity "Farkli cozunurlukte ayni fotograflar araniyor" -Status "$grupSayac / $($anahtarGruplari.Count)  $anahtar" -PercentComplete ($grupSayac * 100 / $anahtarGruplari.Count)
        }
        $adayDosyalar = $anahtarGruplari[$anahtar]
        if ($adayDosyalar.Count -lt 2) { continue }
        # Gorsel karsilastirma yavas oldugu icin onizlemede yalnizca aday sayisi verilir
        if ($PreviewOnly) { $sayim.rescandidates += $adayDosyalar.Count; continue }

        $parmakIzleri = New-Object System.Collections.Generic.List[object]
        foreach ($f in $adayDosyalar) {
            $fp = Get-ImageFingerprint -Path $f.FullName
            if ($fp) {
                $fp | Add-Member -MemberType NoteProperty -Name FileInfo -Value $f
                $parmakIzleri.Add($fp)
            } else {
                $okunamayan++
                Write-Log "Atlandi (okunamadi): $($f.Name)" DarkYellow
            }
        }
        if ($parmakIzleri.Count -lt 2) { continue }

        # NOT: "@($parmakIzleri)" (List[object] -> object[]) PowerShell 5.1'in dinamik
        # parametre baglayicisinda "Bağımsız değişken türleri eşleşmiyor" (ArgumentException)
        # hatasina yol aciyor. ".ToArray()" kullanarak bu sorunu onluyoruz.
        $kumeler = Resolve-DuplicateClusters -Fingerprints $parmakIzleri.ToArray() -Threshold $hammingEsigi
        foreach ($kume in $kumeler) {
            $sonuc = Select-DuplicateWinnerAndLosers -Cluster $kume
            foreach ($kaybeden in $sonuc.Losers) {
                if (-not (Test-Path -LiteralPath $resolutionDupFolder)) {
                    New-Item -ItemType Directory -Path $resolutionDupFolder | Out-Null
                }
                $pairedMov = Get-PairedMov $kaybeden.FileInfo
                if (Move-ToFolder -f $kaybeden.FileInfo -folder $resolutionDupFolder) {
                    $tasinanCozunurluk++
                    if ($pairedMov -and -not (Test-LivePhotoMov $pairedMov)) {
                        if (Move-ToFolder -f $pairedMov -folder $resolutionDupFolder) {
                            $tasinanCozunurlukMov++
                        }
                    }
                }
            }
        }
    }

    if (-not $GuiMode) { Write-Progress -Activity "Farkli cozunurlukte ayni fotograflar araniyor" -Completed }

    $sayim.resdup = $tasinanCozunurluk
    if ($tasinanCozunurluk -eq 0) {
        Write-Log "Farkli cozunurlukte ayni fotograf bulunamadi." Yellow
    } else {
        Write-Log "$tasinanCozunurluk adet dusuk cozunurluklu kopya '$resolutionDupFolder' klasorune tasindi." Green
        if ($tasinanCozunurlukMov -gt 0) {
            Write-Log "Bunlarla eslesen $tasinanCozunurlukMov adet Live Photo videosu (.MOV) da ayni klasore tasindi." Green
        }
    }
    if ($okunamayan -gt 0) {
        Write-Log "$okunamayan adet dosya okunamadigi icin karsilastirmaya dahil edilmedi." Yellow
    }
}

if (-not $GuiMode) { Write-Host "" }
if (Test-Durdur) { Write-Log "Islem durduruldu; kalan dosyalara dokunulmadi." Yellow } else { Write-Log "Islemler tamamlandi." Cyan }
foreach ($ad in $sayim.Keys) { Write-Sayi $ad $sayim[$ad] }
Write-Sayi 'recyclebin' ([int]$kutuVar)
if ($PreviewOnly) { exit 0 }
if ($GuiMode) {
    $devamEt = $false
} else {
    $devamEt = Ask-YesNo "Ana menuye donup baska islem yapmak ister misiniz?"
}

}

Write-Log ""
$logPath = Join-Path $root ("HEIC_Donustur_Log_" + (Get-Date -Format "yyyyMMdd_HHmmss") + ".txt")
try {
    $logLines | Out-File -LiteralPath $logPath -Encoding UTF8 -ErrorAction Stop
} catch {
    Write-Log "Islem ozeti kaydedilemedi: $($_.Exception.Message)" Yellow
    $logPath = $null
}
if ($GuiMode) {
    if ($logPath) { [Console]::WriteLine("LOGFILE|$logPath") }
    if (Test-Durdur) { exit 3 }
    Write-GuiProgress 100 100 "Tamamlandi"
} else {
    if ($logPath) { Write-Host "Islem ozeti kaydedildi: $logPath" -ForegroundColor Cyan }
    Write-Host ""
    Write-Host "Islem tamamlandi." -ForegroundColor Cyan
    Read-Host "Kapatmak icin Enter'a basin"
}
