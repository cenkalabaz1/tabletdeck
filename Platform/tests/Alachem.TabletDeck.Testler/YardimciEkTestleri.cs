namespace Alachem.TabletDeck.Testler;

public class YardimciEkTestleri
{
    /// <summary>Yardımcı overlay-live.json'ı okurken üstüne yazmak Katman iş parçacığını öldürmemeli.</summary>
    [Fact]
    public void Okunan_dosyaya_yazma_hatasi_gecici_sayilir()
    {
        var klasor = Directory.CreateTempSubdirectory("td-yardimci-").FullName;
        try
        {
            string hedef = Path.Combine(klasor, "overlay-live.json"), gecici = hedef + ".tmp";
            File.WriteAllText(hedef, "{}"); File.WriteAllText(gecici, "{}");
            using (new FileStream(hedef, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                var hata = Record.Exception(() => File.Move(gecici, hedef, true));
                Assert.IsType<UnauthorizedAccessException>(hata);
                Assert.True(Katman.Gecici(hata));
            }
            Assert.False(Katman.Gecici(new NullReferenceException()));
        }
        finally { Directory.Delete(klasor, true); }
    }
}
