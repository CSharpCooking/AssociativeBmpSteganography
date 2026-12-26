using System.Buffers.Binary;
using System.Security.Cryptography;

namespace AssociativeBmp;

/// <summary>
/// Ключевая перестановка номеров носителей {0..n-1} без массива в памяти: сеть Фейстеля
/// с блужданием по циклу. Алгоритм и константы совпадают с AssocStegoBmp.linq.
/// </summary>
public sealed class IndexPermutation
{
    private const int Rounds = 4;
    private const int Iterations = 200_000;

    private readonly uint _count;
    private readonly int _halfBits;
    private readonly uint _mask;
    private readonly ulong[] _roundKeys = new ulong[Rounds];

    /// <param name="salt">Соль для вывода ключей раундов; без неё берётся постоянная соль скрипта.</param>
    public IndexPermutation(int count, string password, byte[]? salt = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        _count = (uint)count;

        int bits = 1;
        while ((1L << bits) < count) bits++;
        _halfBits = (bits + 1) / 2;
        _mask = (1u << _halfBits) - 1;

        var material = Rfc2898DeriveBytes.Pbkdf2(
            password, salt ?? "AssocStego/BMP/v1"u8, Iterations, HashAlgorithmName.SHA256, sizeof(ulong) * Rounds);
        for (int i = 0; i < Rounds; i++)
            _roundKeys[i] = BinaryPrimitives.ReadUInt64LittleEndian(material.AsSpan(i * sizeof(ulong)));
    }

    /// <summary>Порядковый номер в номер носителя (взаимно однозначно).</summary>
    public int Map(int index)
    {
        uint x = (uint)index;
        do
        {
            uint left = x & _mask, right = (x >> _halfBits) & _mask;
            foreach (ulong key in _roundKeys)
                (left, right) = (right, left ^ Round(right, key));
            x = (right << _halfBits) | left;
        }
        while (x >= _count);
        return (int)x;
    }

    private uint Round(uint x, ulong key)
    {
        ulong v = (x + 0x9E3779B97F4A7C15UL) ^ key;
        v *= 0xBF58476D1CE4E5B9UL; v ^= v >> 27;
        v *= 0x94D049BB133111EBUL; v ^= v >> 31;
        return (uint)v & _mask;
    }
}
