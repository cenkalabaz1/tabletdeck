-- Kişisel Yönetim panelinin salt okunur "Kaydedilen veriler" sayfası için ortak sözleşme:
--   sistem.kayitli_veriler(tur, anahtar, baslik, guncelleme, hesap_id, icerik)
-- Panel bu görünümü app_tabletdeck rolüyle okur. Rol, sistem şemasında yalnız SELECT yetkisine sahiptir (KisiselGecis her geçişten sonra yeniden verir).
-- deck.belgeler uygulama geneline aittir: iPad girişsiz kumanda ettiği için belgeler hesaba bölünmez.
--   guncelleme  : son kaydın zamanı
--   guncelleyen : kaydı yapan hesap (çerez varsa), girişsiz kayıtta NULL. 001'de tanımlıdır; burada hesap_id adıyla verilir.
-- Gizli alan yok: belgelerde parola ya da anahtar tutulmaz. iPad eşleştirme anahtarı pairing.key dosyasında kalır, veritabanına girmez.
-- Belgelerdeki "key" alanları klavye kısayolu ya da gösterge ölçütü adıdır.

CREATE VIEW sistem.kayitli_veriler AS
SELECT b.ad          AS tur,
       b.ad          AS anahtar,
       CASE b.ad
           WHEN 'ayarlar'  THEN 'Panel ayarları'
           WHEN 'masa'     THEN 'Masa araçları (not, görev, klasör, oturum)'
           WHEN 'gosterge' THEN 'Oyun içi gösterge'
           WHEN 'oyuncu'   THEN 'Oyuncu araçları (enerji, FPS hedefi, eşikler)'
           WHEN 'masaustu' THEN 'Masaüstü uygulaması'
           WHEN 'temizlik' THEN 'Gereksiz dosya kuralları'
           WHEN 'kasa'     THEN 'Kayıt kasası (oyun kayıt yedekleri)'
           WHEN 'isik'     THEN 'Klavye aydınlatması'
           ELSE b.ad
       END           AS baslik,
       b.guncelleme  AS guncelleme,
       b.guncelleyen AS hesap_id,
       b.veri        AS icerik
FROM deck.belgeler b;

COMMENT ON VIEW sistem.kayitli_veriler IS 'Kişisel Yönetim → Kaydedilen veriler (salt okunur). Sütunlar: tur, anahtar, baslik, guncelleme, hesap_id, icerik.';
