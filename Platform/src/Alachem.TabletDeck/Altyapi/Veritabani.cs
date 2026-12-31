using System.Data;
using System.Text.Json;
using System.Text.Json.Nodes;
using Npgsql;
using NpgsqlTypes;

namespace Alachem.TabletDeck;

/// <summary>Sorgu satırı: sütun adı → değer. JSON'a sütun adlarıyla gider (arayüzle sözleşme bu adlardır).</summary>
public sealed class Satir : Dictionary<string, object?>
{
    public long Id(string k = "id") => Convert.ToInt64(this[k]);
    public string Metin(string k) => this[k]?.ToString() ?? "";
    public bool Mantik(string k) => this[k] is true;
}

/// <summary>Bağlantı havuzu (rol başına bir NpgsqlDataSource). İlk istekte kurulur: bağlantı kayıtlı değilse program yine açılır.</summary>
public sealed class Veritabani(Func<string> dsn) : IDisposable
{
    public Veritabani(string dsn) : this(() => dsn) { }
    readonly object _kilit = new(); NpgsqlDataSource? _kaynak;
    NpgsqlDataSource Kaynak()
    {
        lock (_kilit)
            try { return _kaynak ??= NpgsqlDataSource.Create(dsn()); }
            catch (InvalidOperationException e) { throw new NpgsqlException(e.Message, e); }   // bağlantı kayıtlı değil: ulaşılamayan veritabanıyla aynı
    }
    public async Task<NpgsqlConnection> AcAsync() => await Kaynak().OpenConnectionAsync();
    public void Dispose() => _kaynak?.Dispose();
}

public static class Db
{
    static readonly JsonSerializerOptions Secenek = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = null, DictionaryKeyPolicy = null,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>jsonb parametresi.</summary>
    public static NpgsqlParameter Jsonb(object? deger) =>
        new() { NpgsqlDbType = NpgsqlDbType.Jsonb, Value = deger is null ? "{}" : deger is string s ? s : JsonSerializer.Serialize(deger, Secenek) };

    /// <summary>DİKKAT: dizi parametresi (ANY($1)) tek başına verilirse C# onu parametre listesi sanar → (object)dizi yazın.</summary>
    public static NpgsqlCommand Komut(this NpgsqlConnection c, string sql, params object?[] p)
    {
        var k = new NpgsqlCommand(sql, c);
        foreach (var v in p) k.Parameters.Add(v as NpgsqlParameter ?? new NpgsqlParameter { Value = v ?? DBNull.Value });
        return k;
    }

    public static async Task<List<Satir>> SatirlarAsync(this NpgsqlConnection c, string sql, params object?[] p)
    {
        await using var k = c.Komut(sql, p);
        await using var r = await k.ExecuteReaderAsync();
        var liste = new List<Satir>();
        while (await r.ReadAsync()) liste.Add(Oku(r));
        return liste;
    }

    public static async Task<Satir?> SatirAsync(this NpgsqlConnection c, string sql, params object?[] p) =>
        (await c.SatirlarAsync(sql, p)).FirstOrDefault();

    public static async Task<T?> DegerAsync<T>(this NpgsqlConnection c, string sql, params object?[] p)
    {
        await using var k = c.Komut(sql, p);
        var v = await k.ExecuteScalarAsync();
        if (v is null || v is DBNull) return default;
        return v is T t ? t : (T)Convert.ChangeType(v, Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T));
    }

    public static async Task<int> CalistirAsync(this NpgsqlConnection c, string sql, params object?[] p)
    {
        await using var k = c.Komut(sql, p);
        return await k.ExecuteNonQueryAsync();
    }

    public static async Task<bool> VarMiAsync(this NpgsqlConnection c, string sql, params object?[] p) =>
        await c.SatirAsync(sql, p) is not null;

    static Satir Oku(NpgsqlDataReader r)
    {
        var s = new Satir();
        for (int i = 0; i < r.FieldCount; i++)
        {
            var ad = r.GetName(i);
            if (r.IsDBNull(i)) { s[ad] = null; continue; }
            s[ad] = r.GetDataTypeName(i) switch
            {
                "date" => r.GetFieldValue<DateOnly>(i),
                "json" or "jsonb" => JsonNode.Parse(r.GetString(i)),
                "inet" or "cidr" => r.GetValue(i).ToString(),
                _ => r.GetValue(i),
            };
        }
        return s;
    }
}
