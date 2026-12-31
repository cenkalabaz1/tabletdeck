-- Onay bekleme kalktı: kayıt olan herkes hemen kullanıcı olur. Hesap durumu yalnız etkin / kapali.
-- Eski bekleyen kayıtlar açılır, reddedilenler kapalı sayılır.
UPDATE kimlik.hesaplar SET durum = 'etkin' WHERE durum = 'bekliyor';
UPDATE kimlik.hesaplar SET durum = 'kapali' WHERE durum = 'reddedildi';
ALTER TABLE kimlik.hesaplar ALTER COLUMN durum SET DEFAULT 'etkin';
ALTER TABLE kimlik.hesaplar DROP CONSTRAINT IF EXISTS hesaplar_durum_check;
ALTER TABLE kimlik.hesaplar ADD CONSTRAINT hesaplar_durum_check CHECK (durum IN ('etkin', 'kapali'));
DROP INDEX IF EXISTS kimlik.hesap_bekleyen;
