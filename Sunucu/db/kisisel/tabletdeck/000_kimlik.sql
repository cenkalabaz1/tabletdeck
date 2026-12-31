-- TabletDeck'in hesap şeması; yalnız `tabletdeck` veritabanında durur, başka uygulamayla paylaşılmaz.
-- Geçiş çalıştırıcısı (TabletDeck: Altyapi/DeckGecis.cs, `--kur`) süper kullanıcıyla, tek işlemde, SET ROLE tabletdeck_owner ile çalıştırır.
-- İlk hesap yönetici olur, sonrakiler hemen açılır (004); oturum anahtarının yalnız sha256 özeti tutulur;
-- 12 saat mutlak / 2 saat boşta; hatalı giriş kullanıcı başına 15 dk'da 5, IP başına 30; önemli işlemler denetime yazılır.
-- Hesap isteğe bağlıdır; misafir verisi hesap_id NULL ile durur.
-- Kurulu veritabanlarında zaten uygulanmıştır (sistem.gecisler no 0); şema öncekiyle aynıdır.

CREATE SCHEMA kimlik;
CREATE SCHEMA sistem;

CREATE TABLE sistem.gecisler (
    no        integer PRIMARY KEY,
    ad        text NOT NULL,
    uygulandi timestamptz NOT NULL DEFAULT now()
);

CREATE TABLE kimlik.hesaplar (
    id             bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    kullanici_adi  text NOT NULL UNIQUE CHECK (kullanici_adi ~ '^[a-z0-9_.@+-]{3,100}$'),
    ad             text NOT NULL CHECK (length(ad) BETWEEN 1 AND 100),
    eposta         text CHECK (eposta IS NULL OR eposta ~ '^[^@\s]+@[^@\s]+\.[^@\s]+$'),
    telefon        text CHECK (telefon IS NULL OR length(telefon) <= 40),
    parola_ozet    text NOT NULL,
    duzey          text NOT NULL DEFAULT 'kullanici' CHECK (duzey IN ('yonetici', 'kullanici')),
    durum          text NOT NULL DEFAULT 'bekliyor' CHECK (durum IN ('bekliyor', 'etkin', 'reddedildi', 'kapali')),
    profil         jsonb NOT NULL DEFAULT '{}'::jsonb,      -- kişisel bilgiler: doğum günü, adres, notlar, tercih vb.
    tercihler      jsonb NOT NULL DEFAULT '{}'::jsonb,      -- tema, yoğunluk, açılış sayfası
    olusturma      timestamptz NOT NULL DEFAULT now(),
    son_giris      timestamptz,
    parola_degisim timestamptz NOT NULL DEFAULT now(),
    karar_veren    bigint REFERENCES kimlik.hesaplar(id),
    karar          timestamptz
);
CREATE INDEX hesap_bekleyen ON kimlik.hesaplar(olusturma) WHERE durum = 'bekliyor';

CREATE TABLE kimlik.oturumlar (
    anahtar_ozet text PRIMARY KEY,
    hesap_id     bigint NOT NULL REFERENCES kimlik.hesaplar(id),
    acilis       timestamptz NOT NULL DEFAULT now(),
    son_kullanim timestamptz NOT NULL DEFAULT now(),
    bitis        timestamptz NOT NULL,
    kapatildi    timestamptz,
    ip           inet,
    tarayici     text NOT NULL DEFAULT ''
);
CREATE INDEX oturum_hesap ON kimlik.oturumlar(hesap_id) WHERE kapatildi IS NULL;

CREATE TABLE kimlik.giris_denemeleri (
    id            bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    kullanici_adi text NOT NULL,
    ip            inet,
    basarili      boolean NOT NULL,
    zaman         timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX deneme_kullanici ON kimlik.giris_denemeleri(kullanici_adi, zaman);
CREATE INDEX deneme_ip ON kimlik.giris_denemeleri(ip, zaman);

CREATE TABLE kimlik.denetim (
    id       bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    zaman    timestamptz NOT NULL DEFAULT now(),
    hesap_id bigint REFERENCES kimlik.hesaplar(id),     -- NULL: misafir / sistem
    olay     text NOT NULL,
    hedef    text,
    ayrinti  jsonb NOT NULL DEFAULT '{}'::jsonb,
    ip       inet
);
CREATE INDEX denetim_zaman ON kimlik.denetim(zaman DESC);
