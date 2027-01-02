<picture>
  <source media="(prefers-color-scheme: dark)" srcset="gorseller/afis-koyu.jpg">
  <img src="gorseller/afis-acik.jpg" alt="TabletDeck: Windows bilgisayarın için kontrol paneli, iPad’den de kullanılır" width="100%">
</picture>
<p align="center"><a href="../../releases/latest"><b>Son sürümü indir</b></a> · <a href="#kurulum">Kurulum</a> · <a href="../../releases">Bütün sürümler</a></p>

Windows bilgisayarı için kontrol paneli. Aynı ekran bilgisayarda pencerede, iPad'de ve tablette tarayıcıda açılır.

## Ekranlar

<img src="gorseller/pano.jpg" alt="Pano: uygulamalar, sistem değerleri, müzik ve ekranlar" width="100%">

<table><tr>
<td width="50%" valign="top"><img src="gorseller/araclar.jpg" alt="Araçlar" width="100%"><br><b>Araçlar.</b> Bütün pencereler ve bölümler tek yerde.</td>
<td width="50%" valign="top"><img src="gorseller/gorunum.jpg" alt="Görünüm" width="100%"><br><b>Görünüm.</b> Tema, renk, satır aralığı ve pano düzeni.</td>
</tr></table>

<sub>Görsellerdeki adlar ve değerler örnektir.</sub>

## Özellikler

| | |
|---|---|
| **Canlı değerler** | İşlemci, ekran kartı, bellek ve sıcaklık. FPS için RivaTuner Statistics Server gerekir |
| **Ses ve müzik** | Ses çıkışı, uygulama başına ses düzeyi, çalan parça. Ses stüdyosu Equalizer APO ile çalışır |
| **Oyun ve uygulamalar** | Tek yerden açar; Steam ve Epic oyunlarını bulur |
| **Oyun modu** | Oyun açılınca güç planını yükseltir, belleği boşaltır, seçilen uygulamaları kapatır |
| **Ağ** | Uygulama başına trafik; seçilen uygulamanın internetini keser (isteğe bağlı yardımcı, yönetici izni ister) |
| **Depolama** | Büyük ve gereksiz dosyaları bulur, oyun kayıtlarını yedekler |
| **Günlük işler** | Not, yapılacaklar, odak sayacı, hava durumu, genel kısayol tuşları |
| **Düzen** | Kartlar taşınır, boyutlanır; tema ve renk seçilir |

## Nasıl çalışır

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="gorseller/sema-koyu.png">
  <img src="gorseller/sema-acik.png" alt="iPad ve bilgisayardaki pencere TabletDeck’e bağlanır; TabletDeck Windows’u ve yardımcıları yönetir" width="100%">
</picture>

Panel 8765 numaralı kapıda çalışır. Bu bilgisayarda hesapsız kullanılır. Tablet ve telefon **Uzaktan erişim** ile bağlanır: ikisi de Tailscale'de açık olur, aynı TabletDeck hesabıyla girer, bilgisayarda onaylanır.

## Kurulum

1. [Son sürümden](../../releases/latest) `TabletDeck-Kur-<sürüm>.exe` dosyasını indir, çalıştır. Program Files'a kurulur; Windows bir kez yönetici izni ister. .NET içindedir.
2. Başlat menüsünden aç.
3. Tablet ya da telefon için Ayarlar > **Uzaktan erişim**'i aç, karekodu cihazınla okut, iki ekrandaki kod aynıysa onayla.

**Gerekenler:** Windows 10 (2004 ve sonrası) ya da 11, 64 bit. Ayrıntı: [KURULUM.txt](KURULUM.txt)

Yeni sürüm bu sayfadan gelir; program üst çubuktaki **Sürüm** düğmesinde gösterir. "İndir ve kur" denmeden kurulmaz. İmzası doğru olmayan ya da daha eski paket kabul edilmez. 1.0.1 ve öncesinden bir kez yeni setup ile geçilir; PostgreSQL'i yeni sürüm bir kez açılmadan kaldırma, eski ayarların oradan alınır.

| Dosya | Ne işe yarar |
|---|---|
| `TabletDeck-Kur-<sürüm>.exe` | Kurulum ve üstüne güncelleme |
| `pc.json`, `TabletDeck-PC-<sürüm>.tar` | İmzalı güncelleme bilgisi; kurulu program kendisi kullanır |
| `KURULUM.txt` | Kurulum adımları |
| `SHA256SUMS.txt` | İnen dosyaların doğruluğunu denetlemek için |

> Setup Windows yayımcı imzası taşımaz; Windows "tanınmayan yayımcı" uyarısı gösterebilir. İnen dosya `SHA256SUMS.txt` ile denetlenebilir.

## Kaynak kod

| Klasör | İçerik |
|---|---|
| `Platform/src/Alachem.TabletDeck` | Program ve ekranlar |
| `Platform/src/Alachem.TabletDeck/yardimcilar` | Pencere, oyun içi gösterge, uygulama köprüsü ve ağ izleyicisi |
| `Platform/src/Alachem.TabletDeck/Altyapi` | Hesap, giriş, veritabanı kurulumu ve imza denetimi |
| `Platform/src/Alachem.TabletDeck.Kur` | Setup ve kaldırıcı |
| `Platform/tests` | Testler |
| `Platform/tools/tabletdeck-pc-kurulum` | Paketleme ve imzalama |
| `Sunucu/db/kisisel/tabletdeck` | Yalnız isteğe bağlı yerel hesaplar için veritabanı dosyaları |

Derlemek için Windows ve .NET 10 gerekir: `dotnet build Platform/src/Alachem.TabletDeck`

<details><summary>Yeni sürüm</summary>

1. `Uclar.cs` içindeki `Surum` ile `Alachem.TabletDeck.csproj` içindeki `Version` artırılır, `surum-notlari/<sürüm>.md` yazılır ("- " ile başlayan satırlar programda gösterilir).
2. `v<sürüm>` biçiminde etiket: Actions testleri koşar, setup'ı ve `SHA256SUMS.txt` dosyasını **taslak** Release'e koyar.
3. İmza anahtarının bulunduğu bilgisayarda taslaktaki iki dosya aynı klasöre indirilir:
   `powershell -ExecutionPolicy Bypass -File Platform\tools\tabletdeck-pc-kurulum\imzala.ps1 -Setup <TabletDeck-Kur-sürüm.exe> -Notlar surum-notlari\<sürüm>.md`
4. Çıkan `pc.json`, `TabletDeck-PC-<sürüm>.tar` ve yenilenen `SHA256SUMS.txt` Release'e konur, taslak yayımlanır.

Açık anahtar `Platform/tools/tabletdeck-pc-kurulum/pc-acik.pem` dosyasıdır; yoksa sürüm üretilmez. Anahtar bir kez `anahtar-uret.ps1` ile üretilir. 2.0.0 numarası kullanılmaz: program onu 1.0.0'dan önceki eski sürüm sayar.

Depoya konmaz: parola, anahtar (`pairing.key` dahil), kişisel ayarlar ve veritabanı yedeği.

</details>

<details><summary>Testler</summary>

`dotnet test Platform/tests/Alachem.TabletDeck.Testler` geçici bir PostgreSQL ister: `TABLETDECK_PG_PORT` (5432 kabul edilmez) ve `TABLETDECK_PGPASS`. `TABLETDECK_ISCISIZ=1`, `TABLETDECK_SKIP_AUTOSTART=1` ve `TABLETDECK_NO_BROWSER=1` da verilir. `Alachem.TabletDeck.Kur.Testler` hiçbir şey istemez, gerçek kurulum yerlerine yazmaz.

</details>

## Ailenin öbür programları

[BrickLab](../../../bricklab): stok ve fiyat listesi · [MissingBrick](../../../missingbrick): talimattan parça listesi, eksik takibi · [Alachemin](../../../alachemin): oyun altyazısı çevirisi
