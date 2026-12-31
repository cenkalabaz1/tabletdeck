# PC güncellemelerini imzalayan anahtar çifti. Bir kez çalıştırılır; var olanın üstüne yazmaz. Yönetici izni istemez.
#   powershell -ExecutionPolicy Bypass -File tools\tabletdeck-pc-kurulum\anahtar-uret.ps1 [-Klasor <klasör>]
# pc-ozel.dpapi : özel anahtar, bu Windows hesabına bağlı şifreli. Yalnız bu hesapta, bu bilgisayarda açılır; paylaşma, depoya koyma.
# pc-acik.pem   : açık anahtar; setup'a gömülür, gizli değildir.
# Bu Windows hesabı silinirse anahtar açılamaz: yeni çift üretilir, her PC'ye yeni setup bir kez elle kurulur.
param([string]$Klasor = (Join-Path $env:APPDATA 'ALACHEM\TabletDeck-Imza'))
$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force $Klasor | Out-Null
$ozel = Join-Path $Klasor 'pc-ozel.dpapi'; $acik = Join-Path $Klasor 'pc-acik.pem'
dotnet run --project (Join-Path $PSScriptRoot 'imzala') -c Release -v q -- anahtar $ozel $acik
if ($LASTEXITCODE -ne 0) { throw 'Anahtar üretilmedi.' }
Write-Host "Özel anahtar: $ozel`nAçık anahtar: $acik"
Write-Host "Açık anahtarı depoya koy: tools\tabletdeck-pc-kurulum\pc-acik.pem"
