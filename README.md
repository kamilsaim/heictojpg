<p align="center">
  <img src="assets/icon.svg" width="120" height="120" alt="HEIC -> JPEG Donusturucu logosu">
</p>

# HEIC -> JPEG Donusturucu

iPhone'dan gelen `.HEIC` fotograflari `.jpg`'ye ceviren, kopya fotograflari ve
Live Photo videolarini duzenleyen bir Windows araci. Tek yapmaniz gereken
`HEIC_Donustur.exe` dosyasini fotograflarin oldugu klasore kopyalayip cift
tiklamak; kurulum ya da komut satiri bilgisi gerekmez.

## Kullanim

0. [Releases](https://github.com/kamilsaim/heictojpg/releases/latest)
   sayfasindan **`HEIC_Donustur.exe`** dosyasini indirin (isterseniz script
   surumunu iceren `HEIC_Donustur_vX.Y.zip` paketini de kullanabilirsiniz).
1. `HEIC_Donustur.exe` dosyasini icinde HEIC fotograflari olan klasore
   (veya bir ust klasore, alt klasorler de taranir) kopyalayin.
2. Cift tiklayip calistirin; normal bir Windows penceresi acilir.
   *(Ilk calistirmada Windows SmartScreen uyarisi cikarsa **Ek bilgi → Yine de calistir** secenegini tiklayin.)*
3. Klasoru kontrol edin (**Klasor Sec** ile ya da pencereye surukleyip birakarak
   degistirebilirsiniz) ve yapilacak islemleri isaretleyin.
4. **Islemleri Baslat**'a basin. Program once hicbir dosyaya dokunmadan klasoru
   inceler ve ne yapacagini listeler; onaylarsaniz baslar. **Durdur** ile
   istediginiz an durdurabilirsiniz.

> EXE surumu HEIC cozucusunu icinde tasir; **hicbir eklenti kurmaniz gerekmez.**

**HEIC onizleme:** Penceredeki *HEIC onizleme* dugmesi klasordeki HEIC'leri kucuk
resim olarak listeler; tiklayinca buyuk acilir (ok tuslariyla gezinilir, Esc kapatir).
Listenin altindaki *Windows klasorlerinde de goster* ayari, Dosya Gezgini'nde de
HEIC kucuk resimlerini gosterir. Yonetici izni istemez, ayni yerden kapatilir.
Windows eklentileri zaten kuruluysa bu ayara gerek yoktur.

## Ne yapar?

Yalnizca sectiginiz islemler, secilen klasorde (alt klasorler dahil) sirasiyla
calisir:

1. **HEIC -> JPEG donusturur** — bulunan tum `.heic` dosyalarini `.jpg`
   olarak kaydeder, orijinal EXIF yonlendirmesini korur. Cekim tarihi,
   konum (GPS) ve kamera bilgileri JPG'ye aktarilir; JPG'nin dosya tarihi de
   fotografin cekildigi tarihe ayarlanir (galeri uygulamalari dogru siralar).
   iPhone'un genis renk uzayi sRGB'ye cevrilir, renkler soluk cikmaz. Birden fazla
   dosyayi ayni anda (paralel) donusturerek hizlandirir. JPEG kalitesi
   secilebilir (%95 / %90 / %80).
2. **Donusturulen HEIC dosyalarini siler** (isterseniz) — basariyla
   donusturulen HEIC dosyalarini siler. JPG'si onceden var olan bir HEIC, ancak
   o JPG'nin ayni fotografin tam ve saglam kopyasi oldugu dogrulanirsa silinir.
3. **Eslesen Live Photo videolarini (.MOV) siler** (isterseniz) — silinen
   her HEIC ile ayni isimde bir `.mov` varsa, onu da silme secenegi sunar.
4. **AAE dosyalarini siler** (isterseniz) — iOS'un duzenleme/efekt bilgisi
   iceren `.aae` dosyalarini temizler.
5. **Ciftlenen (birebir ayni) resimleri tasir** (isterseniz) — icerigi
   (SHA-256 hash) birebir ayni olan fotograflari bulur, bir kopyasini
   yerinde birakip digerlerini `Ciftlenen_Resimler` klasorune tasir.
6. **Live Photo videolarini ayirir** (isterseniz) — bir fotografla ayni
   isimde eslesen `.mov` dosyalarini `LivePhoto_Videolari` klasorune tasir.
7. **Diger video dosyalarini ayirir** (isterseniz) — `.mp4`, `.mov`,
   `.avi`, `.mkv`, `.wmv`, `.m4v`, `.3gp` uzantili (Live Photo eslesmesi
   olmayan) video dosyalarini `Videolar` klasorune tasir.
8. **Farkli cozunurlukte ayni fotograflari bulur** (isterseniz) — dosya
   adindaki `IMG_####` numarasi ve gorsel benzerlik (fark hash) ile ayni
   fotografin farkli cozunurluklerde kaydedilmis kopyalarini tespit eder
   (orn. HEIC'ten JPEG'e yeniden encode edilen bir kopya ile telefondan
   gelen orijinal JPEG), dusuk cozunurluklu olani `Dusuk_Cozunurluklu_Kopyalar`
   klasorune tasir, yuksek cozunurluklu olan yerinde kalir.

Islem sonunda, ne yapildigina dair bir ozet `HEIC_Donustur_Log_*.txt`
dosyasina kaydedilir.

## Dosyalar

| Dosya | Aciklama |
|---|---|
| `HEIC_Donustur.exe` | Tek dosya calistirilabilir surum (Releases sayfasindan indirilebilir veya `.\build.ps1` ile derlenebilir). |
| `HEIC_Donustur.bat` | Script surumu icin cift tiklayip calistirilacak baslangic dosyasi. |
| `HEIC_Donustur.ps1` | Asil islemi yapan PowerShell scripti. |
| `PhotoDuplicateFinder.ps1` | Farkli cozunurlukteki ayni fotograflari tespit eden yardimci fonksiyonlar (`HEIC_Donustur.ps1` tarafindan kullanilir). |
| `Onizleme.cs` / `HeicOku.cs` / `KucukResim.cs` | Gomulu cozucu, program ici onizleme ve Dosya Gezgini kucuk resimleri. |
| `Launcher.cs` / `build.ps1` | Pencereli arayuz ve onu Windows'un yerlesik `csc.exe` derleyicisiyle tek dosya `HEIC_Donustur.exe` yapan derleme scripti. |

## Gereksinimler

- Windows 10/11 (64 bit)
- Yalnizca script surumu (`HEIC_Donustur.bat`) ve 32 bit Windows icin: Microsoft
  Store'dan **HEIF Image Extensions** ve **HEVC Video Extensions** eklentileri

## Notlar

- Hicbir dosya internete gonderilmez; tum islemler bilgisayarinizda,
  yerel olarak yapilir.
- Silme ve tasima islemlerinin tumu opsiyoneldir ve baslamadan once onay istenir.
- Silinen dosyalar **Geri Donusum Kutusu**'na gider. USB bellek ve ag
  suruculerinde kutu olmadigi icin `Silinecek_Dosyalar` klasorune tasinir.
  Yolu cok uzun olan dosyalar da (Windows bunlari kutuya koyamaz) ayni klasore gider.
- Script surumu (`HEIC_Donustur.bat`) ayni islemleri siyah ekranda, sorular
  sorarak yapar.
- HEIC cozucu olarak [Magick.NET](https://github.com/dlemstra/Magick.NET)
  (Apache-2.0) kullanilir. Icerdigi kutuphanelerin lisanslari programdaki
  *Lisanslar* baglantisindadir. Cozucu ilk calistirmada
  `%LOCALAPPDATA%\HEIC_Donustur` klasorune cikarilir.
