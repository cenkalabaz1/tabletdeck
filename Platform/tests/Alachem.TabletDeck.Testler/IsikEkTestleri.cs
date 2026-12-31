using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;

namespace Alachem.TabletDeck.Testler;

/// <summary>Işık ve aygıtlar: gerçek GG yerine geçici yerel bir sunucu kullanılır; veritabanı gerekmez.</summary>
public class IsikEkTestleri
{
    sealed class SahteGg : IDisposable
    {
        readonly TcpListener dinle = new(IPAddress.Loopback, 0);
        public readonly List<string> Uclar = [];
        public readonly ManualResetEventSlim Yanitla = new(true), Geldi = new(false);
        public string Adres => "127.0.0.1:" + ((IPEndPoint)dinle.LocalEndpoint).Port;
        public SahteGg() { dinle.Start(); _ = Task.Run(async () => { try { while (true) { var c = await dinle.AcceptTcpClientAsync(); _ = Task.Run(() => Isle(c)); } } catch (Exception) { } }); }
        void Isle(TcpClient c)
        {
            using (c)
                try
                {
                    var a = c.GetStream(); var bas = new StringBuilder(); int b;
                    while (!bas.ToString().EndsWith("\r\n\r\n") && (b = a.ReadByte()) >= 0) bas.Append((char)b);
                    var satirlar = bas.ToString().Split("\r\n");
                    var boy = int.Parse(satirlar.First(s => s.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase)).Split(':')[1]);
                    a.ReadExactly(new byte[boy]);
                    lock (Uclar) Uclar.Add(satirlar[0].Split(' ')[1]);
                    Geldi.Set(); Yanitla.Wait(5000);
                    a.Write("HTTP/1.1 200 OK\r\nContent-Length: 2\r\nConnection: close\r\n\r\n{}"u8);
                }
                catch (IOException) { }
        }
        public string[] Al() { lock (Uclar) { var u = Uclar.ToArray(); Uclar.Clear(); return u; } }
        public void Dispose() { Yanitla.Set(); dinle.Stop(); }
    }

    static readonly string[] Kurulum_ = ["/game_metadata", "/bind_game_event", "/game_event"];
    static JsonObject Renk(string etki) => new() { ["color"] = "#ff0000", ["brightness"] = 50, ["zone"] = "all", ["effect"] = etki };

    [Fact]
    public async Task Gg_yeniden_acilinca_isik_geri_gelir_ve_yavas_gg_paneli_dondurmaz()
    {
        var eski = Isik.Cekirdek; var dosya = Path.GetTempFileName();
        void Yaz(string adres) => File.WriteAllText(dosya, new JsonObject { ["address"] = adres }.ToJsonString());
        try
        {
            Isik.Cekirdek = dosya;
            using (var gg = new SahteGg())
            {
                Yaz(gg.Adres);
                Assert.NotNull(Isik.Uygula(Renk("static")));
                Assert.Equal(Kurulum_, gg.Al());
                Assert.True(Isik.Adim()); Assert.Empty(gg.Al());   // sabit renk: 5 saniyeden önce istek yok
                Isik.Uygula(Renk("rainbow")); gg.Al();
                Assert.True(Isik.Adim()); Assert.Equal(["/game_event"], gg.Al());
            }
            File.WriteAllText(dosya, "");                          // GG kapandı
            Assert.False(Isik.Adim());
            Assert.True(J.Dogru(Isik.Anlik()["active"]));
            using (var gg = new SahteGg())                         // yeni kapıyla açıldı
            {
                Yaz(gg.Adres);
                Assert.True(Isik.Adim()); Assert.Equal(Kurulum_, gg.Al());

                gg.Yanitla.Reset(); gg.Geldi.Reset();
                var uygula = Task.Run(() => Isik.Uygula(Renk("static")));
                Assert.True(gg.Geldi.Wait(5000));
                var birak = Task.Run(() => { Isik.Anlik(); Isik.Uygula(new JsonObject { ["action"] = "release" }); });
                Assert.Same(birak, await Task.WhenAny(birak, Task.Delay(1500)));   // GG beklerken durum okunur, bırakılır
                gg.Yanitla.Set();
                Assert.Null(await uygula);                         // geç yanıt bırakmayı ezmez
                Assert.False(J.Dogru(Isik.Anlik()["active"]));
            }
        }
        finally { Isik.Uygula(new JsonObject { ["action"] = "release" }); Isik.Cekirdek = eski; File.Delete(dosya); }
    }

    [Fact]
    public void Ayni_adli_iki_kumanda_ayri_kalir_klasik_ve_le_kaydi_birlesir()
    {
        static JsonObject A(string id, string ad, bool bagli, string tur = "Bluetooth") => new() { ["id"] = id, ["name"] = ad, ["connected"] = bagli, ["kind"] = tur };
        var l = Cihazlar.Birlestir([A("1", "Wireless Controller", true), A("2", "Wireless Controller", true), A("3", "Kulaklık", false), A("4", "Kulaklık", true, "Bluetooth LE"), A("5", "Fare", false, "Bluetooth LE")]);
        Assert.Equal(["4", "1", "2", "5"], l.Select(x => J.S(x!["id"])));
    }
}
