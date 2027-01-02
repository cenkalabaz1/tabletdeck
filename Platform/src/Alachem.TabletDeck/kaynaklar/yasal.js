/* TabletDeck yasal metinleri: KVKK aydınlatma, Gizlilik ve çerezler, Kullanım koşulları, Lisanslar.
   Şirket bilgisi SIRKET'te; boş bırakılan alanlar metinde gösterilmez. Dağıtımdan önce adres, MERSİS, vergi ve
   başvuru e-postası/KEP adresi gerçek bilgilerle doldurulmalıdır (bu bilgiler uydurulmadı).
   SURUM değişirse yeni kayıtlar yeni sürümü onaylar (sunucudaki Uclar.YasalSurum ile aynı olmalı). */
(() => {
  'use strict';
  const SURUM = '2027-01-03';
  const SIRKET = {
    unvan: 'ALACHEM Biyoteknoloji ve Endüstriyel Ürünler Limited Şirketi',
    kisa: 'ALACHEM Biyoteknoloji ve Endüstriyel Ürünler Ltd. Şti.',
    marka: 'ALACHEM',
    adres: 'Reşatbey Mah. Stadyum Cad. Kervansaray Apartmanı No: 51 A, Seyhan / Adana',
    mersis: '',         // MERSİS numarası
    vergiDairesi: '',   // vergi dairesi
    vergiNo: '',        // vergi kimlik numarası
    sicil: '',          // ticaret sicil müdürlüğü ve numarası
    eposta: '',         // KVKK başvuruları ve genel iletişim e-postası
    kep: '',            // kayıtlı elektronik posta (KEP) adresi
    telefon: '',
    web: '',
  };

  const e = s => String(s ?? '').replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
  const tablo = (baslik, satirlar) => !satirlar.length ? '' : `<div class="yasal-tablo"><table><thead><tr>${baslik.map(b => `<th>${b}</th>`).join('')}</tr></thead><tbody>${
    satirlar.map(s => `<tr>${s.map(h => `<td>${h}</td>`).join('')}</tr>`).join('')}</tbody></table></div>`;
  const liste = a => `<ul>${a.map(x => `<li>${x}</li>`).join('')}</ul>`;
  const kimlik = () => [`<b>${e(SIRKET.unvan)}</b>`, SIRKET.mersis && `MERSİS ${e(SIRKET.mersis)}`, SIRKET.adres && e(SIRKET.adres)].filter(Boolean).join(', ');
  const iletisimYollari = () => [
    SIRKET.adres && `yazılı olarak <b>${e(SIRKET.adres)}</b> adresine`,
    SIRKET.kep && `kayıtlı elektronik posta ile <b>${e(SIRKET.kep)}</b> adresine`,
    SIRKET.eposta && `sistemimizde kayıtlı e-posta adresinizden <b>${e(SIRKET.eposta)}</b> adresine`,
  ].filter(Boolean);
  const basvuruCumlesi = (P) => {
    const y = iletisimYollari();
    const yedek = P.basvuru || 'kullandığınız uygulamanın yöneticisi aracılığıyla şirketimize';
    return y.length ? y.join(' ya da ') : yedek;
  };

  // ------------------------------------------------------------------ hesap altyapıları
  const HESAP = P => ({
    veriler: [
      '<b>Kimlik ve iletişim:</b> kullanıcı adı, ad soyad; isteğe bağlı e-posta ve telefon.',
      '<b>Hesap yalnız siz açarsanız vardır.</b> Program bilgisayarda hesapsız çalışır; uzaktan bağlanma ve sunucuya yedekleme hesap ister.',
      '<b>Hesap güvenliği:</b> parolanın geri döndürülemez özeti (scrypt), oturum anahtarının özeti, giriş denemeleri; iki adımlı girişi açarsanız şifreli doğrulama anahtarı ve yedek kodların özeti (kapatınca silinir).',
      '<b>İşlem güvenliği:</b> IP adresi, tarayıcı bilgisi, oturum açılış ve son kullanım zamanı, denetim kaydı (giriş, kayıt, yasal metin onayı, hesap işlemleri).',
    ],
    envanter: [
      ['Hesap ve profil (kullanıcı adı, ad, e-posta, telefon, tercihler)', `ALACHEM sunucusu, yalnız bu uygulamaya ayrılmış veritabanı`, 'Siz hesabınızı silene kadar. Silme isteğinizle hesap hemen kapanır ve 30 gün bekler; bu sürede giriş yaparsanız silme iptal olur. Süre dolunca hesap, oturumlar, denetim kayıtları ve sunucudaki yedekleriniz kalıcı olarak silinir.'],
      ['Oturumlar (anahtar özeti, IP, tarayıcı ya da bilgisayar adı)', 'Aynı', 'Bilgisayar programında 30 gün. Telefondaki bağlanma sayfasında 12 saat, 2 saat hareketsizlikte sona erer. Kaydı, bittikten 30 gün sonra silinir.'],
      ['Şifre yenileme istekleri (kodun kendisi yazılmaz)', 'Aynı', '30 gün.'],
      ['Giriş denemeleri', 'Aynı', '1 gün.'],
      ['Denetim kaydı ve yasal metin onayı', 'Aynı', '2 yıl; hesabınız silinince o da silinir.'],
      ['Veritabanı yedekleri', 'Sunucu diski, erişimi kısıtlı yedek klasörü', 'Son 14 yedek durur, eskisi kendiliğinden silinir. Hesabınızı silseniz de veriniz bu yedeklerde bir süre kalabilir.'],
    ],
    depolama: [
        [`__Host-${e(P.kod)}_sunucu`, 'Zorunlu çerez (HttpOnly, Secure, SameSite=Strict); yalnız sunucunun bağlanma sayfasında', 'Telefonda girdiğiniz hesabı tanımak', 'Tarayıcı kapanınca, en geç 12 saat'],
        ['dil', 'Yerel depolama; sunucunun bağlanma sayfası ve panel', 'Seçtiğiniz dil', 'Siz silene kadar'],
    ],
    hesapNotu: `${e(P.ad)} hesabı yalnız bu uygulamaya aittir; ${e(SIRKET.marka)}'in diğer uygulamalarının hesap ve verileriyle birleştirilmez. Hesaplar, oturumlar ve kaydedilen veriler yalnız ${e(P.ad)}'in kendi yönetici hesabıyla, sunucu üzerinden yönetilir. Yönetici hesap bilgilerinizi, oturum kayıtlarınızı, bilgisayarınızın adını, uzaktan bağlantının hazır olup olmadığını ve bağlı cihaz sayısını görebilir. Yönetim ekranında bilgisayarınızın adresi gösterilmez. Yönetici uygulama üzerinden sizin adınıza bilet alamaz; bilgisayarınızın başında verilen onay olmadan hiçbir cihaz bağlanamaz. Sunucuyu işleten, sunucudaki kayıtlara teknik olarak erişebilir.`,
  });

  // ------------------------------------------------------------------ uygulama profilleri
  const PROFIL = {
      ad: 'TabletDeck', kod: 'tabletdeck', hesap: 'kisisel', ic: false,
      tanim: 'bilgisayar için oyuncu kontrol paneli ve tabletten ya da telefondan uzaktan kumanda',
      kisiler: 'uygulamayı kullanan bireysel kullanıcılar',
      basvuru: 'uygulamadaki <b>Geliştiriciye haber ver</b> düğmesiyle',
      veriler: [
        '<b>Panel verisi:</b> ayarlar, masaüstü bileşenleri (notlar, görevler, klasörler), kaplama, oyuncu araçları, gereksiz dosya kuralları, kayıt kasası ve aydınlatma ayarları.',
        '<b>Profil:</b> isteğe bağlı doğum günü, adres ve notlar.',
        '<b>Eski yerel hesap (yalnız 1.0.16 ve öncesinde bu bilgisayarda açtıysanız):</b> görünüm (tema, renk, yoğunluk, kart sırası ve adları), kısayol uygulamaları, not, yapılacaklar, odak sayacı, görünüm profilleri, rutinler ve girişten sonraki oyun oturumları.',
        '<b>Bilgisayarda okunan yerel bilgiler:</b> çalan medya (ör. şarkı adı), Bluetooth cihaz adları (cihaz kimliği özetlenerek), oyun kütüphaneleri, donanım sensörleri, uygulama başına ağ trafiği ve bağlanılan site adları (ALACHEM ağ izleyicisi kurulduysa; yalnız bu bilgisayarda saklanır), dosya tarama sonuçları.',
        '<b>Bilgisayar kaydı (yalnız TabletDeck hesabıyla giriş yaptıysanız):</b> bilgisayar adı, programın ürettiği rastgele bilgisayar kimliği, bilgisayarın Tailscale adresi ve bağlantı kapısı, hazır olup olmadığı, bağlı cihaz sayısı.',
        '<b>Bağlanan cihazlar (yalnız bilgisayarınızda):</b> cihaz türü ve tarayıcı adı, cihaz anahtarının özeti, eklenme ve son bağlantı zamanı. Onay beklerken cihazın Tailscale adresi ekranda görünür, kaydedilmez.',
        '<b>Destek verisi:</b> hata bildiriminde yazdıklarınız, hesap adınız ve bağlanan cihazın IP adresi.',
      ],
      yerel: 'Hesap isteğe bağlıdır: atlarsanız program bu bilgisayarda çalışır ve sunucumuza bir şey göndermez. Uzaktan bağlanmak için TabletDeck hesabı gerekir. Yerel bilgiler yalnız bilgisayarınızda (%LOCALAPPDATA%\\Alachem\\Deck\\Veriler) tutulur; giriş yaptıysanız sunucuya yalnız bilgisayar kaydı, sizin açtığınız yedek ve hesap işlemleriniz gider. Tablet ya da telefon, sunucunun sayfasında aynı hesapla girer ve bilgisayarınızın ekranında onaylanır; sonra doğrudan bilgisayarınıza bağlanır. Panelin içeriği sunucumuzdan geçmez. Bu bağlantı Tailscale ağında uçtan uca şifrelidir. Bir bilgisayarda başka bir hesap girerse o hesabın ayarları ayrı klasörde tutulur.',
      amaclar: ['kontrol paneli, uzaktan kumanda ve oyuncu araçlarının sunulması', 'ayarlarınızın ve panel verinizin saklanması', 'giriş yaptıysanız tablet ve telefonunuzun yalnız sizin bilgisayarınıza bağlanması ve açtıysanız ayarlarınızın yedeklenmesi', 'hata bildirimlerinin değerlendirilmesi'],
      envanter: [
        ['Panel belgeleri (ayarlar, notlar, görevler vb.)', 'Yalnız bilgisayarınız (Veriler\\belgeler.json)', 'Siz silene kadar.'],
        ['Eski yerel hesabın kişiselleştirmesi', 'Yalnız bilgisayarınız (Veriler\\hesap-verisi.json); yedeklemeyi açtıysanız TabletDeck sunucusu', 'Her değişiklikte üzerine yazılır; siz silene veya hesabınızı silene kadar.'],
        ['Güncelleme paketleri (yalnız siz indirirseniz)', 'Yalnız bilgisayarınız (Veriler\\updates)', 'Kişisel veri içermez; yeni paket eskisinin yerine geçer.'],
        ['Ağ trafiği geçmişi (yalnız ağ izleyicisini kurduysanız): uygulama adı, bağlandığı adresler, miktar', 'Yalnız bilgisayarınız', 'Dakikalık 3 gün, adresler 120 gün, uyarılar 180 gün, saatlik toplam 400 gün; süresi dolan kendiliğinden silinir.'],
        ['Yerel bilgi dosyaları (tarama, sensör, oyun durumu, bu bilgisayarın iç anahtarı)', 'Yalnız bilgisayarınız', 'Siz silene veya uygulamayı kaldırırken silmeyi seçene kadar; çoğu sürekli güncellenir.'],
        ['Bağlantı durumu: bilgisayar adı, hazır mı, cihaz sayısı (yalnız giriş yaptıysanız)', 'TabletDeck sunucusu', 'Beş dakikada bir üzerine yazılır; en çok 10 bilgisayar tutulur, hesap silinince silinir.'],
        ['Bilgisayar kaydı: rastgele kimlik, ad, Tailscale adresi ve kapısı (yalnız giriş yaptıysanız)', 'TabletDeck sunucusu', 'Beş dakikada bir üzerine yazılır; çıkış yapınca ya da hesabınızı silme isteğinizle hemen, 30 gün ses vermeyince kendiliğinden silinir.'],
        ['Bağlantı bileti (telefonunuzdan bağlanırken)', 'TabletDeck sunucusunun belleği, yalnız özeti', 'En çok 60 saniye, bir kez kullanılınca silinir. Bilet alındığı denetim kaydına yazılır (2 yıl).'],
        ['Bağlanan cihazlar', 'Yalnız bilgisayarınız (Veriler\\uzak-cihazlar.json)', 'Siz kaldırana ya da hesabınızı silene kadar; 90 gün kullanılmayan cihaz silinir.'],
        ['Sunucu oturumu', 'Yalnız bilgisayarınız, Windows hesabınıza bağlı şifreli', 'Çıkış yapana kadar, en çok 30 gün.'],
        ['Hata bildirimi', 'Masaüstündeki rapor dosyası ve denetim kaydı', 'Siz silene kadar; denetim kaydı 2 yıl.'],
      ],
      depolama: [
        ['deck-token', 'Oturum depolaması', 'Bu bilgisayardaki pencerenin programı tanıması', 'Pencere kapanınca'],
        ['deck-cihaz', 'Yerel depolama; yalnız bağlanan tablet ya da telefonda', 'Cihazın kendi anahtarı', 'Cihaz bilgisayardan kaldırılınca ya da siz silince'],
        ['deck-greeting', 'Yerel depolama', 'Karşılama mesajı tercihi', 'Siz silene kadar'],
        ['deck-side, deck-odul, net-hide-sys, net-period, pano-sayfa', 'Yerel ve oturum depolaması', 'Menü, kutlama, ağ listesi ve açık sayfa tercihiniz', 'Siz silene kadar; açık sayfa pencere kapanınca'],
        ['tabletdeck_oturum, ks-pencere-tabletdeck', 'Zorunlu çerez ve oturum depolaması', 'Yalnız eski yerel hesapla girerseniz', 'Çıkış yapınca, en geç 30 gün'],
      ],
      ucuncu: [
        ['TabletDeck sunucusu, hesap ve yedek', 'Hesap açar, girer ya da yedeklemeyi açarsanız', 'Hesap bilgileriniz; yedeği açtıysanız düzen, düğme, profil ve ayarlarınız. Oturum ve cihaz anahtarları yedeğe girmez', 'Sunucunun bulunduğu yer'],
        ['TabletDeck sunucusu, bilgisayar kaydı', 'Giriş yaptıysanız, değişince ve 5 dakikada bir', 'Bilgisayar adı ve rastgele kimliği, Tailscale adresi ve kapısı, hazır olup olmadığı, bağlı cihaz sayısı. Panelin içeriği ve cihazların adresi gönderilmez', 'Sunucunun bulunduğu yer'],
        ['TabletDeck sunucusu, cihaz bağlama', 'Telefonunuzdan sunucunun sayfasına girerseniz', 'Kullanıcı adı, parola, cihaz türü ve tarayıcı adı, IP adresi', 'Sunucunun bulunduğu yer'],
        ['Tailscale', 'Sunucumuza ulaşmak ve uzaktan bağlanmak için kendiniz kurarsanız', 'Tailscale hesabınız, cihazlarınızın adı ve ağ bilgisi kendi koşullarına göre Tailscale’de işlenir; panelin içeriğini göremez. TabletDeck hesabınız ona gönderilmez', 'Yurt dışı'],
        ['GitHub', 'Yeni sürüm denetimi ve indirme (açılışta ve 6 saatte bir)', 'Bağlantı gereği IP adresi; hesap, anahtar ve panel verisi gönderilmez', 'Yurt dışı'],
        ['GitHub bildirim sayfası (herkese açık)', 'Yalnız “Geliştiriciye haber ver” ile taslağı açıp gönderirseniz', 'Yazdığınız başlık ve açıklama, uygulama sürümü; e-postanız ve rapor dosyası taslağa konmaz', 'Yurt dışı'],
        ['Microsoft winget kataloğu', 'Yüklü program güncellemeleri denetlenirken', 'Bilgisayardaki winget aracının standart sorgusu; hesap bilgisi yok', 'Yurt dışı'],
        ['SteelSeries GG / Engine', 'Aydınlatma kullanılırken', 'Yalnız bilgisayarın içinde (127.0.0.1), dışarı çıkmaz', 'Yerel'],
        ['Resmî indirme sayfaları, YouTube', 'Yalnız siz bağlantıya basarsanız', 'Uygulama hiçbir şey göndermez; sayfayı tarayıcınız açar', 'Yurt dışı'],
      ],
  };
  // ------------------------------------------------------------------ bölümler
  function bolumlerOlustur(P) {
    const H = HESAP(P);
    const ad = e(P.ad), S = SIRKET, m = e(S.marka);
    const ust = `<p class="yasal-ust">Sürüm ${SURUM} · ${P.kod ? ad + ' · ' : ''}${e(S.kisa)}</p>`;
    const disHizmet = P.ucuncu?.length
      ? `${ad} bazı işlevler için dış hizmetlere bağlanır (ayrıntı: <b>Gizlilik ve çerezler</b> → Dış hizmetler). Bu bağlantılarda yalnız işlevin gerektirdiği en az veri gönderilir; bağlantının doğası gereği IP adresi karşı tarafa görünür.`
      : `${ad} kişisel veri gönderen bir dış hizmete bağlanmaz.`;
    const yurtdisi = P.ucuncu?.some(u => /Yurt dışı/.test(u[3]));

    return [
      {
        id: 'kvkk', baslik: 'KVKK aydınlatma metni', ozet: '6698 sayılı Kanun m.10',
        html: () => `${ust}
<h2>1. Veri sorumlusu</h2>
<p>${ad} ("Uygulama") aracılığıyla işlenen kişisel verilerin veri sorumlusu: ${kimlik()} ("${m}" veya "Şirket").</p>
<p>Bu metin, 6698 sayılı Kişisel Verilerin Korunması Kanunu ("KVKK") m.10 ve Aydınlatma Yükümlülüğünün Yerine Getirilmesinde Uyulacak Usul ve Esaslar Hakkında Tebliğ uyarınca, ${e(P.kisiler)} için hazırlanmıştır.</p>
<h2>2. İşlenen kişisel veri kategorileri</h2>
${liste([...H.veriler, ...(P.veriler || [])])}
${P.yerel ? `<p>${e(P.yerel)}</p>` : ''}${P.ekNot ? `<p>${e(P.ekNot)}</p>` : ''}
<p>Uygulamada özel nitelikli kişisel veri (sağlık, biyometrik, din, ceza mahkûmiyeti vb.) işlenmez; serbest metin alanlarına bu tür bilgi girilmemelidir.</p>
<h2>3. İşleme amaçları</h2>
${liste([
  'hesabın oluşturulması, kimlik doğrulama ve hesap yönetimi',
  ...(P.amaclar || []),
  'bilgi güvenliğinin sağlanması; yetkisiz erişim ve kötüye kullanımın önlenmesi (giriş deneme sınırı, denetim kaydı)',
  'hataların giderilmesi',
  'hukuki yükümlülüklerin yerine getirilmesi, yetkili kurumların taleplerinin karşılanması ve olası uyuşmazlıklarda delil olarak kullanılması',
])}
<h2>4. Hangi veri, hangi amaçla, hangi hukuki sebeple</h2>
${tablo(['Veri', 'Amaç', 'Hukuki sebep (KVKK m.5/2)'], [
  ['Kullanıcı adı, ad soyad, parola özeti; verdiyseniz e-posta ve telefon', 'hesabınızı açmak, kimliğinizi doğrulamak, size ulaşmak', '(c) sözleşmenin kurulması ve ifası'],
  ['Panel yedeği, bilgisayar kaydı ve bağlantı durumu', 'panelinizi saklamak ve geri getirmek, cihazınızı yalnız kendi bilgisayarınıza bağlamak', '(c) sözleşmenin ifası'],
  ['IP adresi, tarayıcı ya da bilgisayar adı, oturumlar, giriş denemeleri', 'hesabınızı ve sistemi yetkisiz erişimden korumak', '(f) meşru menfaat: bilgi güvenliği'],
  ['Denetim kaydı, yasal metin onayı', 'yapılan işlemi ve onayı ispatlamak', '(e) bir hakkın tesisi, kullanılması veya korunması'],
  ['Hata bildiriminde yazdıklarınız', 'sorunu incelemek ve gidermek', '(f) meşru menfaat: hizmetin çalışır tutulması'],
  ['Yetkili kurumun kanuna dayanarak istediği kayıt', 'kanuni yükümlülüğü yerine getirmek', '(ç) hukuki yükümlülük'],
])}
<p>Açık rızanıza dayanan bir işleme yapılmaz. Hesap açmadan da programı bilgisayarınızda kullanabilirsiniz; uzaktan bağlanma, bilgisayarınızın yalnız size açılması için hesap ister. Ad ve kullanıcı adı olmadan hesap açılamaz; e-posta ve telefon isteğe bağlıdır. Hakkınızda yalnız otomatik sistemlerle alınan bir karar yoktur.</p>
<h2>5. Toplama yöntemi</h2>
<p>Veriler; hesap ve kayıt formları ile Uygulamaya girdiğiniz bilgiler, yüklediğiniz dosyalar ve bağlantı sırasında otomatik oluşan kayıtlar (IP adresi, tarayıcı bilgisi, işlem zamanları) aracılığıyla, tamamen veya kısmen otomatik yollarla, elektronik ortamda ve 4. bölümdeki hukuki sebeplere dayanılarak toplanır.</p>
<h2>6. Aktarım</h2>
<p>Kişisel verileriniz satılmaz; reklam, pazarlama veya profil çıkarma amacıyla paylaşılmaz. Veriler ${m}'in kendi yönettiği sunucuda tutulur ve KVKK m.8 uyarınca yalnız şu hâllerde aktarılır:</p>
${liste(['<b>Yetkili kamu kurumları ve yargı mercileri:</b> kanunun zorunlu kıldığı talebi karşılamak için, istenen kayıtla sınırlı olarak.', '<b>Hukuk danışmanı:</b> bir uyuşmazlıkta hakkın korunması için, uyuşmazlığın gerektirdiği kayıtla sınırlı olarak.'])}
<p>${disHizmet}${yurtdisi ? ' Adınız, e-postanız, telefonunuz ve parolanız yurt dışındaki bu hizmetlere gönderilmez.' : ''}</p>
<h2>7. Saklama süresi</h2>
<p>Her kaydın süresi <b>Gizlilik ve çerezler</b> bölümündeki tabloda yazar. Süre bitince veya siz hesabınızı silince kayıt silinir; yedeklerdeki kopya yedeğin süresi dolunca silinir.</p>
<h2>8. KVKK m.11 kapsamındaki haklarınız</h2>
<p>Şirketimize başvurarak;</p>
${liste(['kişisel veri işlenip işlenmediğini öğrenme,', 'kişisel verileriniz işlenmişse buna ilişkin bilgi talep etme,', 'kişisel verilerin işlenme amacını ve bunların amacına uygun kullanılıp kullanılmadığını öğrenme,', 'yurt içinde veya yurt dışında kişisel verilerin aktarıldığı üçüncü kişileri bilme,', 'kişisel verilerin eksik veya yanlış işlenmiş olması hâlinde bunların düzeltilmesini isteme,', 'KVKK m.7\'de öngörülen şartlar çerçevesinde kişisel verilerin silinmesini veya yok edilmesini isteme,', 'düzeltme, silme ve yok etme işlemlerinin, kişisel verilerin aktarıldığı üçüncü kişilere bildirilmesini isteme,', 'işlenen verilerin münhasıran otomatik sistemler vasıtasıyla analiz edilmesi suretiyle aleyhinize bir sonucun ortaya çıkmasına itiraz etme,', 'kişisel verilerin kanuna aykırı olarak işlenmesi sebebiyle zarara uğramanız hâlinde zararın giderilmesini talep etme'])}
<p>haklarına sahipsiniz.</p>
<h2>9. Başvuru</h2>
<p>Verilerinizi <b>Ayarlar → Hesap</b> bölümünden kendiniz indirebilir ve hesabınızı silebilirsiniz. Diğer istekleriniz için Veri Sorumlusuna Başvuru Usul ve Esasları Hakkında Tebliğ'e uygun olarak ${basvuruCumlesi(P)} başvurabilirsiniz. Başvuruda ad soyad, T.C. kimlik numarası (yabancılar için uyruk ve pasaport numarası), tebligat adresi, varsa e-posta ve telefon ile istek konusu bulunur; yazılı başvuru imzalanır.</p>
<p>Başvurunuz en kısa sürede ve en geç 30 gün içinde ücretsiz sonuçlandırılır; işlemin ayrıca bir maliyeti gerektirmesi hâlinde Kişisel Verileri Koruma Kurulunca belirlenen tarifedeki ücret alınabilir. Başvurunuz reddedilir, yanıt yetersiz bulunur veya süresinde yanıt verilmezse, yanıtı öğrendiğiniz tarihten itibaren 30 ve her hâlde başvuru tarihinden itibaren 60 gün içinde Kurula şikâyette bulunabilirsiniz.</p>`,
      },
      {
        id: 'gizlilik', baslik: 'Gizlilik ve çerezler', ozet: 'Ne tutulur, ne kadar süre',
        html: () => `${ust}
<h2>Tutulan kayıtlar ve saklama süreleri</h2>
${tablo(['Kayıt', 'Nerede', 'Saklama süresi'], [...(P.hesapEnvanter || H.envanter), ...(P.envanter || [])]) || '<p>Bu uygulama kişisel veri içeren bir kayıt tutmaz.</p>'}
${(P.hesapNotu || H.hesapNotu) ? `<p>${P.hesapNotu || H.hesapNotu}</p>` : ''}
<h2>Çerezler ve yerel depolama</h2>
<p>Reklam, analitik, sosyal medya veya üçüncü taraf izleme çerezi <b>kullanılmaz</b>; yalnız hizmetin çalışması için zorunlu kayıtlar vardır (açık rıza gerektirmez):</p>
${tablo(['Ad', 'Tür', 'Amaç', 'Süre'], [...(P.hesapDepolama || H.depolama), ...(P.depolama || [])]) || '<p>Bu uygulama çerez veya yerel depolama kaydı kullanmaz.</p>'}
<h2>Dış hizmetler</h2>
${P.ucuncu?.length ? `${tablo(['Hizmet', 'Ne zaman', 'Gönderilen', 'Konum'], P.ucuncu)}
<p>Bu hizmetlere kimlik veya iletişim bilginiz gönderilmez (e-posta bildirimi gibi işlevin kendisi gerektirmedikçe).</p>`
    : `<p>${ad} kişisel veri gönderen bir dış hizmete bağlanmaz.</p>`}`,
      },
      {
        id: 'kosullar', baslik: 'Kullanım koşulları', ozet: 'Kullanıcı sözleşmesi',
        html: () => `${ust}
<h2>1. Taraflar ve konu</h2>
<p>Bu koşullar, ${e(S.unvan)} ("${m}") tarafından sunulan ${ad} (${e(P.tanim)}) ile kullanıcı arasındaki ilişkiyi düzenler. Hesap oluşturarak veya Uygulamayı kullanarak bu koşulları kabul etmiş olursunuz. Hesap isteğe bağlıdır; uzaktan bağlanma ve sunucuya yedekleme için gereklidir.${P.ic ? ` Uygulama ${m} çalışanlarına ve ${m}'in yetkilendirdiği kişilere yönelik bir şirket içi araçtır; çalışanlar için iş sözleşmesi ve şirket iç düzenlemeleri de ayrıca geçerlidir.` : ''}</p>
<h2>2. Hesap ve güvenlik</h2>
${liste([
  'Kayıt sırasında doğru bilgi vermeyi kabul edersiniz. Hesabınız kayıtla hemen açılır; kurallara aykırı kullanımda hesap kapatılabilir.',
  'Parolanızı gizli tutmak ve başkalarıyla paylaşmamak sizin sorumluluğunuzdadır. Hesabınızla yapılan işlemler size ait sayılır.',
  'Bilgisayarınızda bir cihazı onaylarsanız o cihaz bilgisayarınızı yönetebilir. Yalnız kendi cihazınızı, iki ekrandaki kod aynıysa onaylayın; kaybolan cihazı Ayarlar › Uzaktan erişim bölümünden kaldırın.',
  'Yetkisiz bir kullanım fark ederseniz derhal parolanızı değiştirin ve yöneticiye bildirin.',
])}
<h2>3. Kabul edilebilir kullanım</h2>
${liste([
  'Uygulamayı yalnız hukuka uygun amaçlarla ve amacına uygun biçimde kullanabilirsiniz.',
  'Yetkiniz olmayan verilere veya sistemlere erişmeye çalışmak, güvenlik önlemlerini aşmak, sistemi aşırı yüklemek veya otomatik araçlarla izinsiz veri toplamak yasaktır.',
  'Başkalarının kişisel verilerini, yalnız işin gerektirdiği ölçüde ve KVKK\'ya uygun olarak girebilirsiniz; gereksiz veya özel nitelikli veri girmemelisiniz.',
  'Yüklediğiniz dosya ve içeriklerin hukuka uygun olduğundan ve gerekli haklara sahip olduğunuzdan siz sorumlusunuz; zararlı yazılım içeren dosya yüklenemez.',
])}
<h2>4. Hizmetin kapsamı ve değişiklikler</h2>
<p>${m}, Uygulamanın özelliklerini geliştirebilir, değiştirebilir, bakım için geçici olarak durdurabilir veya sona erdirebilir. Kesintisiz ve hatasız çalışma garanti edilmez; mümkün olan durumlarda önemli değişiklikler önceden duyurulur.</p>
<h2>5. Sorumluluk</h2>
<p>Uygulamanın sunduğu hesaplama, tanıma ve öneriler yardımcı niteliktedir; ${P.ic ? 'ticari, mali ve resmî kararlar ile beyanlarda kayıtların doğruluğu ilgili birimlerce kontrol edilmelidir' : 'sonuçları kendi kontrolünüzle kullanmalısınız'}. Uygulama "olduğu gibi" sunulur; ${m}, kanunun izin verdiği ölçüde dolaylı zararlar, kâr ve veri kaybından sorumlu tutulamaz. Önemli verilerinizin ayrıca yedeğini almanız önerilir. Kast ve ağır ihmal hâlleri ile kanunen sınırlanamayan sorumluluklar saklıdır.</p>
<h2>6. Fikri mülkiyet</h2>
<p>Uygulamanın yazılımı, arayüzü, metinleri ve markası ${m}'e aittir. Girdiğiniz verilerin hakları size veya ilgili hak sahibine aittir; ${m} bunları yalnız hizmeti sunmak için işler. Ayrıntı: <b>Lisanslar</b>.</p>
<h2>7. Hesabın kapatılması</h2>
<p>Hesabınızı dilediğiniz zaman Ayarlar › Hesap bölümünden kalıcı olarak silebilirsiniz. Bu koşulların ihlali hâlinde ${m} hesabı askıya alabilir veya kapatabilir. Kapatma sonrası verilerin akıbeti <b>Gizlilik ve çerezler</b> bölümünde açıklanmıştır.</p>
<h2>8. Uygulanacak hukuk</h2>
<p>Bu koşullar Türkiye Cumhuriyeti kanunlarına tabidir. Uyuşmazlıklarda ${m}'in merkezinin bulunduğu yer mahkemeleri ve icra daireleri yetkilidir; tüketici sıfatıyla hareket eden kullanıcıların 6502 sayılı Kanun'dan doğan hakları saklıdır.</p>
<h2>9. Değişiklik</h2>
<p>${m} bu koşulları güncelleyebilir; güncel sürüm bu sayfada yayımlanır. Önemli değişikliklerden sonra kullanıma devam etmeniz, yeni sürümü kabul ettiğiniz anlamına gelir; hesaplı uygulamalarda yeniden onay istenebilir.</p>`,
      },
      {
        id: 'lisans', baslik: 'Lisanslar', ozet: 'Telif, marka ve açık kaynak',
        html: () => `${ust}
<h2>Telif ve marka</h2>
${P.lisans
  ? `<p>${ad} uygulamasının kaynak kodu <b>${e(P.lisans)}</b> lisansıyla dağıtılır; bu lisansın size tanıdığı kullanma, inceleme, değiştirme ve dağıtma hakları saklıdır ve bu metindeki hiçbir hüküm o hakları kısıtlamaz. Lisans metni kurulum klasöründeki LICENSE dosyasındadır. "${m}" ve "${ad}" adları ile logoları ${e(S.unvan)}'ne aittir; lisans bunların marka olarak kullanılmasına izin vermez, değiştirilmiş sürümler başka bir adla dağıtılmalıdır.</p>`
  : `<p>${ad} dahil ${m} uygulamalarının kaynak kodu, arayüz tasarımı, simgeleri, metinleri ve "${m}" adı ile logosu ${e(S.unvan)}'ne aittir ve 5846 sayılı Fikir ve Sanat Eserleri Kanunu ile 6769 sayılı Sınai Mülkiyet Kanunu kapsamında korunur. Yazılı izin olmaksızın kopyalanamaz, çoğaltılamaz, tersine mühendislik yapılamaz veya ticari amaçla kullanılamaz.</p>`}
${P.marka ? `<p>${e(P.marka)}</p>` : ''}
<h2>Açık kaynak bileşenler</h2>
<p>Uygulamalarımız aşağıdaki açık kaynak bileşenlerden yararlanabilir; her biri kendi lisansına tabidir:</p>
${tablo(['Bileşen', 'Lisans'], P.lisanslar || [['.NET ve ASP.NET Core (Microsoft)', 'MIT'], ['Npgsql', 'PostgreSQL Lisansı'], ['PostgreSQL', 'PostgreSQL Lisansı']])}
<p>Lisans metinleri ilgili projelerin resmî kaynaklarında yer alır${P.lisansNotu ? '; ' + e(P.lisansNotu) : ''}.</p>
<h2>İhlal bildirimi</h2>
<p>Haklarınızın ihlal edildiğini düşünüyorsanız ${basvuruCumlesi(P)} bildirimde bulunabilirsiniz.</p>`,
      },
    ];
  }

  // ------------------------------------------------------------------ uygulamayı seç ve çiz
  const bolumler = bolumlerOlustur(PROFIL);
  // Eski bağlantılar (#veri, #cerez, #fikri …) yeni bölümlere yönlenir.
  const ESKI = { veri: 'gizlilik', cerez: 'gizlilik', ucuncu: 'gizlilik', fikri: 'lisans' };

  /** Sekmeli görünüm: sekmeKap ve metinKap içine çizer. Döner: göster(id). */
  function ciz(sekmeKap, metinKap, ilk) {
    const dugmeler = new Map();
    metinKap.translate = false; metinKap.lang = 'tr';   // yasal metnin kendisi Türkçedir, arayüz dili değişse de çevrilmez
    function goster(id) {
      const b = bolumler.find(x => x.id === (ESKI[id] || id)) || bolumler[0];
      for (const [k, d] of dugmeler) { d.setAttribute('aria-selected', String(k === b.id)); d.tabIndex = k === b.id ? 0 : -1; }
      metinKap.innerHTML = `<h1>${e(b.baslik)}</h1>` + b.html();
      metinKap.scrollTop = 0;
      return b.id;
    }
    sekmeKap.replaceChildren();
    for (const b of bolumler) {
      const d = document.createElement('button'); d.type = 'button'; d.setAttribute('role', 'tab');
      const s = document.createElement('b'); s.textContent = b.baslik; const k = document.createElement('small'); k.textContent = b.ozet;
      d.append(s, k); d.addEventListener('click', () => { goster(b.id); sekmeKap.dispatchEvent(new CustomEvent('ay-sekme', { detail: b.id })); });
      dugmeler.set(b.id, d); sekmeKap.append(d);
    }
    goster(ilk);
    return goster;
  }

  /** Uygulama içi pencere: yasal metinleri sayfadan ayrılmadan, uygulamanın üstünde gösterir. */
  let pencere = null;
  function ac(id) {
    if (!pencere) {
      pencere = document.createElement('dialog');
      pencere.className = 'ay-pencere';
      pencere.setAttribute('aria-label', 'Gizlilik ve yasal');
      pencere.innerHTML = `<div class="ay-pencere-bas"><b>${e(PROFIL.ad)} · Gizlilik ve yasal</b><button type="button" class="ay-pencere-kapat" aria-label="Kapat">×</button></div>
<div class="sekmeli"><nav class="sekmeler" role="tablist" aria-label="Yasal metinler"></nav><article class="yasal-metin" tabindex="0"></article></div>`;
      document.body.append(pencere);
      const sekmeler = pencere.querySelector('.sekmeler');
      pencere.querySelector('.ay-pencere-kapat').addEventListener('click', () => pencere.close());
      pencere.addEventListener('click', ev => { if (ev.target === pencere) pencere.close(); });   // dışına tıklayınca kapanır
      pencere.goster = ciz(sekmeler, pencere.querySelector('.yasal-metin'), id);
    } else pencere.goster(id);
    if (!pencere.open) pencere.showModal();
  }
  // Uygulama sayfalarındaki /yasal.html bağlantıları yeni sekme yerine bu pencerede açılır
  // (Ctrl/orta tık ve /yasal.html sayfasının kendisi hariç).
  if (location.pathname !== '/yasal.html') {
    document.addEventListener('click', ev => {
      if (ev.defaultPrevented || ev.button !== 0 || ev.ctrlKey || ev.metaKey || ev.shiftKey || ev.altKey) return;
      const a = ev.target.closest?.('a[href^="/yasal.html"]');
      if (!a || a.closest('.ay-pencere')) return;
      ev.preventDefault();
      ac(new URL(a.href).hash.slice(1));
    });
  }

  window.DECK_YASAL = { surum: SURUM, sirket: SIRKET, profil: PROFIL, bolumler, ciz, ac };
})();
