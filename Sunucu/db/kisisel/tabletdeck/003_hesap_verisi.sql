-- TabletDeck hesapları: giriş yapan kullanıcının KİŞİSELLEŞTİRMESİ hesabına kaydedilir.
-- İçerik: görünüm (tema, renk, yoğunluk, sütun, kart sırası/boyutu/adı), kısayol uygulamaları, not, yapılacaklar,
-- odak sayacı, görünüm profilleri, rutinler ve girişten sonraki oyun oturumları.
-- Gönderilmeyenler (TabletDeck arayüzü süzer): uygulama kataloğu/kütüphanesi, modül aç/kapa ve bilgisayar ayarları,
-- entegrasyonlar (ışık, kasa, gösterge), eşleştirme anahtarı. Bunlar deck.belgeler'de uygulama geneline aittir.
-- Hesap başına tek satır; yeni kayıt eskisinin üstüne yazılır. Kullanıcı panelden silebilir.
CREATE TABLE deck.hesap_verisi (
    hesap_id   bigint PRIMARY KEY REFERENCES kimlik.hesaplar(id),
    icerik     jsonb NOT NULL CHECK (jsonb_typeof(icerik) = 'object'),
    ozet       text NOT NULL,                                   -- içeriğin sha256'sı (değişmediyse yazılmaz)
    bayt       integer NOT NULL CHECK (bayt BETWEEN 2 AND 262144),
    guncelleme timestamptz NOT NULL DEFAULT now()
);

CREATE OR REPLACE VIEW sistem.kayitli_veriler AS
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
FROM deck.belgeler b
UNION ALL
SELECT 'hesap', 'hesap-' || a.hesap_id, 'Hesap ayarları · ' || h.ad, a.guncelleme, a.hesap_id, a.icerik
FROM deck.hesap_verisi a JOIN kimlik.hesaplar h ON h.id = a.hesap_id;

COMMENT ON VIEW sistem.kayitli_veriler IS 'Geliştirici yönetimi → Kaydedilen veriler (salt okunur). Sütunlar: tur, anahtar, baslik, guncelleme, hesap_id, icerik.';
