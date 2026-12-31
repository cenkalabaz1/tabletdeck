using System.Buffers.Binary;
using System.Numerics;
using System.Security.Cryptography;

namespace Alachem.TabletDeck;

/// <summary>scrypt (RFC 7914). Dış paket yerine burada; RFC test vektörleri ve Python hashlib.scrypt ile birebir sınanır.</summary>
public static class Scrypt
{
    public static byte[] Turet(byte[] parola, byte[] tuz, int n, int r, int p, int uzunluk)
    {
        if (n < 2 || (n & (n - 1)) != 0) throw new ArgumentException("N ikinin kuvveti olmalı.");
        int blok = 128 * r;
        byte[] b = Rfc2898DeriveBytes.Pbkdf2(parola, tuz, 1, HashAlgorithmName.SHA256, p * blok);
        var x = new uint[32 * r]; var v = new uint[32 * r * n]; var t = new uint[32 * r];
        for (int i = 0; i < p; i++)
        {
            var parca = b.AsSpan(i * blok, blok);
            for (int k = 0; k < x.Length; k++) x[k] = BinaryPrimitives.ReadUInt32LittleEndian(parca[(k * 4)..]);
            RoMix(x, v, t, n, r);
            for (int k = 0; k < x.Length; k++) BinaryPrimitives.WriteUInt32LittleEndian(parca[(k * 4)..], x[k]);
        }
        return Rfc2898DeriveBytes.Pbkdf2(parola, b, 1, HashAlgorithmName.SHA256, uzunluk);
    }

    static void RoMix(uint[] x, uint[] v, uint[] t, int n, int r)
    {
        int len = 32 * r;
        for (int i = 0; i < n; i++) { Array.Copy(x, 0, v, i * len, len); BlockMix(x, t, r); }
        for (int i = 0; i < n; i++)
        {
            int j = (int)(x[(2 * r - 1) * 16] & (uint)(n - 1));
            for (int k = 0; k < len; k++) x[k] ^= v[j * len + k];
            BlockMix(x, t, r);
        }
    }

    static void BlockMix(uint[] b, uint[] y, int r)
    {
        Span<uint> xx = stackalloc uint[16];
        b.AsSpan((2 * r - 1) * 16, 16).CopyTo(xx);
        for (int i = 0; i < 2 * r; i++)
        {
            for (int k = 0; k < 16; k++) xx[k] ^= b[i * 16 + k];
            Salsa208(xx);
            int hedef = (i % 2 == 0 ? i / 2 : r + i / 2) * 16;   // çiftler başa, tekler sona
            xx.CopyTo(y.AsSpan(hedef, 16));
        }
        Array.Copy(y, b, 32 * r);
    }

    static void Salsa208(Span<uint> b)
    {
        Span<uint> x = stackalloc uint[16]; b.CopyTo(x);
        for (int i = 0; i < 8; i += 2)
        {
            x[4] ^= R(x[0] + x[12], 7); x[8] ^= R(x[4] + x[0], 9); x[12] ^= R(x[8] + x[4], 13); x[0] ^= R(x[12] + x[8], 18);
            x[9] ^= R(x[5] + x[1], 7); x[13] ^= R(x[9] + x[5], 9); x[1] ^= R(x[13] + x[9], 13); x[5] ^= R(x[1] + x[13], 18);
            x[14] ^= R(x[10] + x[6], 7); x[2] ^= R(x[14] + x[10], 9); x[6] ^= R(x[2] + x[14], 13); x[10] ^= R(x[6] + x[2], 18);
            x[3] ^= R(x[15] + x[11], 7); x[7] ^= R(x[3] + x[15], 9); x[11] ^= R(x[7] + x[3], 13); x[15] ^= R(x[11] + x[7], 18);
            x[1] ^= R(x[0] + x[3], 7); x[2] ^= R(x[1] + x[0], 9); x[3] ^= R(x[2] + x[1], 13); x[0] ^= R(x[3] + x[2], 18);
            x[6] ^= R(x[5] + x[4], 7); x[7] ^= R(x[6] + x[5], 9); x[4] ^= R(x[7] + x[6], 13); x[5] ^= R(x[4] + x[7], 18);
            x[11] ^= R(x[10] + x[9], 7); x[8] ^= R(x[11] + x[10], 9); x[9] ^= R(x[8] + x[11], 13); x[10] ^= R(x[9] + x[8], 18);
            x[12] ^= R(x[15] + x[14], 7); x[13] ^= R(x[12] + x[15], 9); x[14] ^= R(x[13] + x[12], 13); x[15] ^= R(x[14] + x[13], 18);
        }
        for (int i = 0; i < 16; i++) b[i] += x[i];
    }

    static uint R(uint a, int b) => BitOperations.RotateLeft(a, b);
}
