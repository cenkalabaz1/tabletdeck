# TabletDeck PC setup'ı: yayin\TabletDeck-Kur-<sürüm>.exe. Tek dosya; .NET içindedir. Hiçbir şey kurmaz, yayımlamaz.
#   powershell -ExecutionPolicy Bypass -File tools\tabletdeck-pc-kurulum\paket.ps1 [-Cikti <klasör>] [-SkipTests]
# Sürüm Uclar.Surum'dan, imza anahtarı bu klasördeki pc-acik.pem'den gelir. İmzalama: imzala.ps1.
# Yalnız deneme: -AcikAnahtar <pem>
param([string]$Cikti = '', [string]$AcikAnahtar = '', [switch]$SkipTests)
$ErrorActionPreference = 'Stop'
if (-not $AcikAnahtar) { $AcikAnahtar = Join-Path $PSScriptRoot 'pc-acik.pem' }  # param içinde $PSScriptRoot boş kalabilir
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot); $proje = Join-Path $root 'src\Alachem.TabletDeck'; $kur = Join-Path $root 'src\Alachem.TabletDeck.Kur'
if (-not (Test-Path -LiteralPath $AcikAnahtar -PathType Leaf)) { throw "İmza anahtarı yok: $AcikAnahtar (önce anahtar-uret.ps1)" }
$AcikAnahtar = (Resolve-Path -LiteralPath $AcikAnahtar).ProviderPath
$m = Select-String -LiteralPath (Join-Path $proje 'Uclar.cs') -Pattern 'public const string Surum = "(\d+\.\d+\.\d+)"' | Select-Object -First 1
if (-not $m) { throw 'Uclar.Surum okunamadı.' }; $surum = $m.Matches[0].Groups[1].Value
if (-not $Cikti) { $Cikti = Join-Path $root 'yayin' }
New-Item -ItemType Directory -Force $Cikti | Out-Null; $Cikti = (Resolve-Path -LiteralPath $Cikti).ProviderPath
if (-not $SkipTests) { foreach ($t in 'Alachem.TabletDeck.Testler', 'Alachem.TabletDeck.Kur.Testler') { dotnet test (Join-Path $root "tests\$t") -c Release --nologo -v q; if ($LASTEXITCODE -ne 0) { throw 'Testler geçmedi; setup üretilmedi.' } } }
$gecici = Join-Path $Cikti ('gecici-' + [guid]::NewGuid().ToString('N')); $u = Join-Path $gecici 'uygulama'
try {
  dotnet publish $proje -c Release -o $u --nologo -v q -p:KendiDotnet=1 -p:DebugType=none "-p:AcikAnahtarYeri=$AcikAnahtar"
  if ($LASTEXITCODE -ne 0) { throw 'Yayın derlemesi başarısız.' }

  # .NET: derleyen bilgisayardaki 10.0'ın en yenisi; ana program ve yardımcı pencereler aynı klasörü kullanır
  $dn = Split-Path -Parent ((Get-Command dotnet).Source); $rt = Join-Path $u 'runtime'
  $v = (Get-ChildItem (Join-Path $dn 'shared\Microsoft.WindowsDesktop.App') -Directory | Where-Object Name -Match '^10\.0\.\d+$' | Sort-Object { [version]$_.Name } | Select-Object -Last 1).Name
  if (-not $v) { throw '.NET 10 Desktop Runtime bulunamadı.' }
  foreach ($y in "host\fxr\$v", "shared\Microsoft.NETCore.App\$v", "shared\Microsoft.AspNetCore.App\$v", "shared\Microsoft.WindowsDesktop.App\$v") {
    if (-not (Test-Path -LiteralPath (Join-Path $dn $y))) { throw ".NET parçası yok: $y" }
    New-Item -ItemType Directory -Force (Split-Path -Parent (Join-Path $rt $y)) | Out-Null; Copy-Item -LiteralPath (Join-Path $dn $y) (Join-Path $rt $y) -Recurse
  }
  Get-ChildItem (Join-Path $rt 'shared\Microsoft.WindowsDesktop.App') -Directory -Recurse | Where-Object { $_.Name -match '^[a-z]{2}(-[A-Za-z]+)?$' -and $_.Name -ne 'tr' } | Remove-Item -Recurse -Force
  foreach ($y in 'LICENSE.txt', 'ThirdPartyNotices.txt') { if (Test-Path -LiteralPath (Join-Path $dn $y)) { Copy-Item -LiteralPath (Join-Path $dn $y) (Join-Path $rt $y) } }

  # Veritabanı kurulum dosyaları (--kur, exe'nin yanındaki db\tabletdeck'i bulur), anlatım, kaldırıcı
  New-Item -ItemType Directory -Force (Join-Path $u 'db') | Out-Null
  Copy-Item -LiteralPath (Join-Path (Split-Path -Parent $root) 'Sunucu\db\kisisel\tabletdeck') (Join-Path $u 'db') -Recurse
  Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'KURULUM.txt') $u
  dotnet build $kur -c Release -o (Join-Path $gecici 'kaldir') --nologo -v q "-p:Version=$surum"; if ($LASTEXITCODE -ne 0) { throw 'Kaldırıcı derlenmedi.' }
  Copy-Item -LiteralPath (Join-Path $gecici 'kaldir\TabletDeck-Kur.exe') (Join-Path $u 'kaldir.exe')

  # İçine girmemesi gerekenler
  $kotu = @(Get-ChildItem $u -Recurse -File | Where-Object { $_.Name -match '\.(env|pem|dpapi|key|pfx|log|bak|dump|pdb|sqlite|db)$|^pgpass|^appsettings\.Development|^(sunucu|geri-yukle)\.json$|Tabletdeck\.Sunucu' })
  if ($kotu.Count) { throw "Pakete girmemesi gereken dosya: $($kotu.Name -join ', ')" }
  foreach ($y in 'Alachem.TabletDeck.exe', 'kaynaklar', 'betikler', 'db\tabletdeck\001_tabletdeck.sql', 'helpers\DeckHost\DeckHost.exe', 'helpers\OverlayBridge\OverlayBridge.exe', 'helpers\UiBridge\UiBridge.exe', 'helpers\AgIzleyici\Alachem.AgIzleyici.exe', 'helpers\AgIzleyici\coreclr.dll') { if (-not (Test-Path -LiteralPath (Join-Path $u $y))) { throw "Pakette eksik: $y" } }
  $anahtar = [IO.File]::ReadAllText($AcikAnahtar) -creplace '-----[A-Z ]+-----|\s', ''
  if ([Text.Encoding]::GetEncoding(28591).GetString([IO.File]::ReadAllBytes((Join-Path $u 'Alachem.TabletDeck.dll'))).IndexOf($anahtar, [StringComparison]::Ordinal) -lt 0) { throw 'Açık anahtar programa girmemiş.' }
  # Kendi .NET'iyle açılıyor mu (veri klasörü geçici; ağ ve veritabanı kullanmaz)
  $env:TABLETDECK_DATA = Join-Path $gecici 'veri'; $env:TABLETDECK_ENV = Join-Path $gecici 'yok.env'
  try { $c = & (Join-Path $u 'Alachem.TabletDeck.exe') --check | Select-Object -First 1 } finally { Remove-Item Env:TABLETDECK_DATA, Env:TABLETDECK_ENV }
  if ("$c".TrimStart([char]0xFEFF) -notlike "ok TabletDeck $surum*") { throw "Paketlenen program çalışmadı: $c" }

  Add-Type -AssemblyName System.IO.Compression.FileSystem; $zip = Join-Path $gecici 'uygulama.zip'
  $z = [IO.Compression.ZipFile]::Open($zip, 'Create')
  try { foreach ($f in Get-ChildItem $u -Recurse -File) { [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($z, $f.FullName, $f.FullName.Substring($u.Length + 1).Replace('\', '/'), 'Optimal') } } finally { $z.Dispose() }
  dotnet build $kur -c Release -o (Join-Path $gecici 'kur') --nologo -v q "-p:Version=$surum" "-p:Uygulama=$zip"; if ($LASTEXITCODE -ne 0) { throw 'Setup derlenmedi.' }
  $exe = Join-Path $Cikti "TabletDeck-Kur-$surum.exe"; Move-Item -LiteralPath (Join-Path $gecici 'kur\TabletDeck-Kur.exe') $exe -Force
  if ((Get-Item -LiteralPath $exe).VersionInfo.ProductVersion -ne $surum -or (Get-Item -LiteralPath $exe).Length -lt (Get-Item -LiteralPath $zip).Length) { throw 'Setup eksik üretildi.' }
} finally { if (Test-Path -LiteralPath $gecici) { Remove-Item -LiteralPath $gecici -Recurse -Force } }
Write-Host ("Hazır: {0} ({1} MB, .NET {2})`nSHA-256: {3}" -f $exe, [math]::Round((Get-Item -LiteralPath $exe).Length / 1MB, 1), $v, (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash.ToLowerInvariant())
