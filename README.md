<p align="center"><img src="gorseller/ikon.png" width="96" alt="TabletDeck simgesi"></p>
<h1 align="center">TabletDeck</h1>
<p align="center">Windows bilgisayarı için kontrol paneli; aynı ağdaki iPad'den de kullanılır.<br>Sürüm <b>1.0.3</b> · <a href="../../releases/latest">İndir</a></p>

![Pano](gorseller/pano.jpg)

Görseldeki değerler örnektir.

## Neler yapar

- İşlemci, ekran kartı, bellek ve sıcaklık değerlerini canlı gösterir. FPS için RivaTuner Statistics Server gerekir.
- Ses çıkışını, uygulamaların ses düzeyini ve çalan müziği yönetir. Ses stüdyosu Equalizer APO ile çalışır.
- Oyun ve uygulamaları tek yerden açar; Steam ve Epic oyunlarını bulur.
- Oyun modu: oyun açılınca güç planını yükseltir, belleği boşaltır, seçilen uygulamaları kapatır.
- Uygulama başına ağ trafiğini gösterir, seçilen uygulamanın internetini keser (isteğe bağlı yardımcı, yönetici izni ister).
- Büyük ve gereksiz dosyaları bulur, oyun kayıtlarını yedekler.
- Not, yapılacaklar, odak sayacı, hava durumu ve genel kısayol tuşları vardır.
- Kartlar taşınır, boyutlanır; tema ve renk seçilir.

## Sistem

```mermaid
flowchart LR
  IPAD["iPad<br>tarayıcı"] -- "aynı ağ, eşleştirme anahtarı" --> TD
  PENCERE["Bilgisayardaki pencere"] --> TD["TabletDeck<br>Windows programı"]
  TD --> DB[("Bu bilgisayardaki dosyalar<br>panel ayarları")]
  TD --> YARDIMCI["Yardımcılar<br>pencere, gösterge, ağ izleyici"]
  TD --> WIN["Windows<br>ses, güç, ekran, uygulamalar"]
  TD --> HAVA["Open-Meteo<br>yalnız şehir seçilirse"]
  TD -. "isteğe bağlı: ayar yedeği" .-> SUNUCU["TabletDeck sunucusu<br>ayrı program"]
```

Panel 8765 numaralı kapıda çalışır. iPad, paneldeki "iPad eşleştir" bağlantısıyla bağlanır. Hesap açmak isteğe bağlıdır.

## Kurulum

Kurulum dosyaları [Releases](../../releases/latest) sayfasındadır.

| Dosya | Ne işe yarar |
|---|---|
| `TabletDeck-Kur-1.0.3.exe` | Kurulum ve üstüne güncelleme; .NET içindedir |
| `pc.json`, `TabletDeck-PC-1.0.3.tar` | İmzalı güncelleme bilgisi; kurulu program kendisi kullanır |
| `KURULUM.txt` | Kurulum adımları |
| `SHA256SUMS.txt` | İnen dosyaların doğruluğunu denetlemek için |

1. `TabletDeck-Kur-1.0.3.exe` dosyasını çalıştır. Yönetici izni istemez.
2. Başlat menüsünden aç. Başka program kurmak gerekmez; ayrıntı [KURULUM.txt](KURULUM.txt) dosyasındadır.

**Güncelleme:** Program yeni sürümü bu sayfadan kendisi görür, üst çubuktaki **Sürüm** düğmesinde yazar. "İndir ve kur" denmeden kurulmaz; imzası doğru olmayan ya da eski sürüm kabul edilmez. 1.0.1 ve öncesinden bir kez yeni setup ile geçilir; PostgreSQL'i yeni sürüm bir kez açılmadan kaldırma, eski ayarların oradan alınır.

Setup Windows'un tanıdığı bir yayımcı sertifikasıyla imzalı değildir; "tanınmayan yayımcı" uyarısı görünebilir.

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

## Yeni sürüm

1. `Uclar.cs` içindeki `Surum` ile `Alachem.TabletDeck.csproj` içindeki `Version` artırılır, `surum-notlari/<sürüm>.md` yazılır ("- " ile başlayan satırlar programda gösterilir), `README.md` güncellenir.
2. `v1.0.3` biçiminde etiket: Actions testleri koşar, setup'ı ve `SHA256SUMS.txt` dosyasını **taslak** Release'e koyar.
3. İmza anahtarının bulunduğu bilgisayarda taslaktaki iki dosya aynı klasöre indirilir:
   `powershell -ExecutionPolicy Bypass -File Platform\tools\tabletdeck-pc-kurulum\imzala.ps1 -Setup <TabletDeck-Kur-1.0.3.exe> -Notlar surum-notlari\1.0.3.md`
4. Çıkan `pc.json`, `TabletDeck-PC-1.0.3.tar` ve yenilenen `SHA256SUMS.txt` Release'e konur, taslak yayımlanır.

Açık anahtar `Platform/tools/tabletdeck-pc-kurulum/pc-acik.pem` dosyasıdır; yoksa sürüm üretilmez. Anahtar bir kez `anahtar-uret.ps1` ile üretilir.

2.0.0 numarası kullanılmaz: program onu 1.0.0'dan önceki eski sürüm sayar.

## Testler

`dotnet test Platform/tests/Alachem.TabletDeck.Testler` geçici bir PostgreSQL ister: `TABLETDECK_PG_PORT` (5432 kabul edilmez) ve `TABLETDECK_PGPASS`. `TABLETDECK_ISCISIZ=1`, `TABLETDECK_SKIP_AUTOSTART=1` ve `TABLETDECK_NO_BROWSER=1` da verilir. `Alachem.TabletDeck.Kur.Testler` hiçbir şey istemez, gerçek kurulum yerlerine yazmaz.

## Buraya konmaz

Parola, anahtar (`pairing.key` dahil), kişisel ayarlar ve veritabanı yedeği.
