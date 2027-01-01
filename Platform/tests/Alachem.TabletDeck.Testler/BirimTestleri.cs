using System.Text.Json.Nodes;

namespace Alachem.TabletDeck.Testler;

/// <summary>Veritabanı gerektirmeyen saf işlevler (Python sürümünün test_server / test_setup_apps / test_widgets beklentileri).</summary>
public class BirimTestleri
{
    [Fact]
    public void DualSense_bos_ve_dugme_cozumu()
    {
        byte[] rapor = [1, 128, 128, 128, 128, 0, 0, 0, 8, 0, 0, .. new byte[53]];
        var s = Cihazlar.DualSense(rapor)!;
        Assert.Empty(s["buttons"]!.AsArray());
        Assert.True(Math.Abs(J.Sayi(s["lx"])!.Value) < .01);
        rapor[8] = 0x20 | 8;
        Assert.Contains("A", J.Metinler(Cihazlar.DualSense(rapor)!["buttons"]));
        Assert.Null(Cihazlar.DualSense([0, 0, 0]));
    }

    [Fact]
    public void Winget_ciktisi()
    {
        var r = Kurulum.WingetCoz("\x1b[0mName Id Version Available\nNVIDIA App 11  Nvidia.NVIDIAApp  11.0.1  11.0.4\nSpotify  Spotify.Spotify  1.2.16.0\nGG  SteelSeries.GG  Unknown  123.0.0\n");
        Assert.Equal("update", J.S(r["nvidia"]!["status"])); Assert.Equal("11.0.4", J.S(r["nvidia"]!["available"]));
        Assert.Equal("no-update", J.S(r["spotify"]!["status"])); Assert.Equal("unknown", J.S(r["gg"]!["status"]));
        Assert.False(r.ContainsKey("afterburner"));
        Assert.Equal([1, 2, 3, 0, 0], Kurulum.SurumDizisi("v1.2.3-beta")!);
        Assert.Null(Kurulum.SurumDizisi("Unknown"));
    }

    [Fact]
    public void Ag_oturumlari_bosluga_gore_bolunur()
    {
        // 2 KB altı dakikalar sayılmaz; 5 dakikadan uzun boşluk yeni oturum açar.
        var o = AgTrafik.OturumBul([(0, 5000, 100), (60, 3000, 0), (120, 100, 100), (300, 4000, 0), (1000, 2048, 0), (1060, 10, 0)]);
        Assert.Equal(2, o.Count);
        Assert.Equal((0L, 300L, 12000L, 100L), o[0]);
        Assert.Equal((1000L, 1000L, 2048L, 0L), o[1]);
        Assert.Empty(AgTrafik.OturumBul([(0, 10, 10)]));
    }

    [Fact]
    public void Nvidia_satiri()
    {
        var o = NvidiaAkis.Coz("NVIDIA GeForce RTX 3070 Laptop GPU, 4, 54, 210, 405, 1300, 8192, 18.50, 115.00, [N/A], 581.57");
        Assert.Equal("NVIDIA GeForce RTX 3070 Laptop GPU", J.S(o["gpuName"])); Assert.Equal(54, J.Sayi(o["temperature"]));
        Assert.Null(o["fanPercent"]); Assert.Equal("581.57", J.S(o["driver"]));
        Assert.Throws<FormatException>(() => NvidiaAkis.Coz("eksik, 1"));
    }

    [Fact]
    public void Temizlik_kurallari()
    {
        var k = Temizlik.Dogrula(JsonNode.Parse("""[{"id":"crash","days":30,"enabled":false},{"id":"temp","days":7,"enabled":true}]"""));
        Assert.Equal("temp", J.S(k[0]!["id"])); Assert.False(J.Dogru(k[1]!["enabled"]));
        Assert.Throws<DeckHatasi>(() => Temizlik.Dogrula(JsonNode.Parse("""[{"id":"temp","days":6,"enabled":true},{"id":"crash","days":30,"enabled":true}]""")));
        Assert.Throws<DeckHatasi>(() => Temizlik.Dogrula(JsonNode.Parse("""[{"id":"temp","days":14,"enabled":1},{"id":"crash","days":30,"enabled":true}]""")));
    }

    [Fact]
    public void Gorunum_dogrulama_komut_ve_bilinmeyen_alanlari_reddeder()
    {
        foreach (var v in new[] { """{"command":"calc.exe"}""", """{"order":["evil"]}""", """{"sizes":{"notes":"huge"}}""", """{"theme":"invisible"}""" })
            Assert.Throws<DeckHatasi>(() => Masa.GorunumDogrula(JsonNode.Parse(v)));
        var g = Masa.GorunumDogrula(JsonNode.Parse("""{"order":["notes"]}"""));
        var sira = J.Metinler(g["order"]).ToList();
        Assert.Equal("requirements", sira[0]); Assert.Equal("notes", sira[1]); Assert.Equal(Sema.Moduller.Length, sira.Count);
    }

    [Fact]
    public void Isik_karesi_22x6()
    {
        var kare = Isik.Kare(new JsonObject { ["color"] = "#ff0000", ["brightness"] = 50, ["effect"] = "static" }, 0);
        Assert.Equal(132, kare.Count); Assert.Equal("[128,0,0]", kare[0]!.ToJsonString());
        Assert.Equal(new[] { 1.0, 0, 0 }, Isik.HsvRgb(0, 1, 1));
    }

    [Fact]
    public void Aktarim_karsilastirmasi_anahtar_sirasini_yok_sayar()
    {
        Assert.True(Aktarim.Esit(JsonNode.Parse("""{"a":1,"b":[1.0,{"c":"x"}]}"""), JsonNode.Parse("""{"b":[1,{"c":"x"}],"a":1}""")));
        Assert.False(Aktarim.Esit(JsonNode.Parse("""{"a":[1,2]}"""), JsonNode.Parse("""{"a":[2,1]}""")));
        Assert.False(Aktarim.Esit(JsonNode.Parse("""{"a":true}"""), JsonNode.Parse("""{"a":1}""")));
    }

    [Fact]
    public void Python_tur_denetimleri()
    {
        Assert.True(J.Tam(JsonNode.Parse("5"))); Assert.False(J.Tam(JsonNode.Parse("5.0"))); Assert.False(J.Tam(JsonNode.Parse("true")));
        Assert.False(J.SayiMi(JsonNode.Parse("false"))); Assert.True(J.SayiMi(JsonValue.Create(2.5)));
    }

    [Fact]
    public void Surum_sirasi_ve_sunucu_adresi_kurali()
    {
        Assert.True(Guncelleme.Yeni("1.0.2", "1.0.1")); Assert.True(Guncelleme.Yeni("1.0.10", "1.0.9")); Assert.False(Guncelleme.Yeni("1.0.1", "1.0.1")); Assert.False(Guncelleme.Yeni("1.0.0", "1.0.1"));
        Assert.Equal(Uclar.Surum, typeof(Uclar).Assembly.GetName().Version!.ToString(3));
        Assert.Equal("https://tabletdeck.ag1.ts.net", SunucuBaglantisi.Sunucumuz([("Intel Wi-Fi", "kotu.ts.net"), ("Tailscale Tunnel", "Ag1.ts.net")])); Assert.Null(SunucuBaglantisi.Sunucumuz([("Intel Wi-Fi", "kotu.ts.net"), ("Tailscale Tunnel", "")]));
        Assert.True(Uclar.TailscaleMi("100.64.0.1") && Uclar.TailscaleMi("100.127.1.1")); Assert.False(Uclar.TailscaleMi("100.128.0.1") || Uclar.TailscaleMi("192.168.1.5") || Uclar.TailscaleMi("10.0.0.2"));
        Assert.Equal("https://pi.agim.ts.net:49754", SunucuBaglantisi.AdresCoz(" PI.agim.ts.net:49754/ ")); Assert.Equal(SunucuBaglantisi.Yerel, SunucuBaglantisi.AdresCoz("http://localhost:49754"));
        foreach (var k in new[] { null, "", "http://pi.agim.ts.net", "http://192.168.1.5:49754", "https://kotu.example", "https://pi.agim.ts.net.kotu.example", "https://a@pi.agim.ts.net", "https://pi.agim.ts.net/x", "https://pi.agim.ts.net:99999" }) Assert.Null(SunucuBaglantisi.AdresCoz(k));
    }

    [Fact]
    public void Hesap_verisi_yalniz_kisisel_alanlari_tutar()
    {
        var s = HesapVerisi.Suz(new System.Text.Json.Nodes.JsonObject { ["view"] = new System.Text.Json.Nodes.JsonObject(), ["note"] = "x", ["modules"] = true, ["apps"] = 1, ["integrations"] = 2 });
        Assert.Equal(["view", "note"], s.Select(p => p.Key).ToArray());
    }

    [Fact]
    public void Bildirim_taslaginda_kisisel_bilgi_ve_dosya_yolu_yok()
    {
        var adres = Uclar.Taslak(new Dictionary<string, string> { ["category"] = "Öneri", ["title"] = @"Açılmıyor C:\Users\ayse\Desktop\oyun.exe", ["description"] = "Şöyle oldu & bitti\n" + @"\\sunucu\pay\gizli.txt" + "\nhttps://ornek.net/sayfa\nd:/oyunlar/kayıt 1/x.sav\nson satır", ["steps"] = new string('a', 5000), ["contact"] = "ayse@ornek.com" });
        Assert.StartsWith("https://github.com/cenkalabaz1/tabletdeck/issues/new?title=", adres); Assert.True(adres.Length < 4000);
        var m = Uri.UnescapeDataString(adres); foreach (var g in new[] { "ayse", "gizli", "oyunlar", "kayıt 1", "ornek.com" }) Assert.DoesNotContain(g, m);
        Assert.Contains("Şöyle oldu & bitti", m); Assert.Contains("son satır", m); Assert.Contains("https://ornek.net/sayfa", m); Assert.Contains("%26", adres);
    }
}
