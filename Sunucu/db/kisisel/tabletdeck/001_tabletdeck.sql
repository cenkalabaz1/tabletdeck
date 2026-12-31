-- TabletDeck — kendi veritabanı (`tabletdeck`). Bu PC'ye ait kullanıcı ayarları ve kalıcı panel verisi.
-- Her belge, eski Python sürümünün bir ayar dosyasının karşılığıdır (ör. settings.json → 'ayarlar') ve bütün olarak doğrulanıp yazılır.
-- Veritabanında OLMAYANLAR (dosya olarak %LOCALAPPDATA%\Alachem\Deck\Veriler'de kalır):
--   önbellek: catalog.json (uygulama kataloğu + simgeler), setup-versions.json, scan.json, glasswire.json, sensors.json, Gerekli-uygulamalar.txt
--   yardımcılarla canlı dosya alışverişi: *-live.json, game-state.json, overlay-status.json, desktop-status.json, desktop-control.json
--   sır: pairing.key (iPad eşleştirme anahtarı) · tarayıcı profili: WindowProfile · kayıt yedekleri: SaveVault\*.zip

CREATE SCHEMA deck;

CREATE TABLE deck.belgeler (
    ad          text PRIMARY KEY CHECK (ad IN ('ayarlar', 'masa', 'gosterge', 'oyuncu', 'masaustu', 'temizlik', 'kasa', 'isik')),
    veri        jsonb NOT NULL CHECK (jsonb_typeof(veri) IN ('object', 'array')),
    surum       int NOT NULL DEFAULT 1,
    guncelleme  timestamptz NOT NULL DEFAULT now(),
    guncelleyen bigint REFERENCES kimlik.hesaplar(id) ON DELETE SET NULL
);

COMMENT ON TABLE deck.belgeler IS 'ayarlar=settings.json · masa=desk-widgets.json · gosterge=overlay-settings.json · oyuncu=player-tools.json · '
                                   'masaustu=desktop-settings.json · temizlik=junk-rules.json · kasa=save-vault.json · isik=lighting.json';
