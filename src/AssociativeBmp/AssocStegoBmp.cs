using System.Buffers.Binary;
using AssociativeProtection;

namespace AssociativeBmp;

/// <summary>
/// Ассоциативное встраивание байтов в BMP. Контейнером служит собственная плоскость
/// младших битов изображения: в ней правятся только несовпавшие позиции маски.
/// </summary>
/// <remarks>
/// Запись: длина сообщения (4 байта, big-endian) и сообщение. На символ отводится столько
/// носителей, сколько битов в эталоне. При 16 эталонах символ равен полубайту и формат
/// совместим с AssocStegoBmp.linq, при 256 эталонах символ равен байту.
/// </remarks>
public sealed class AssocStegoBmp
{
    private const int HeaderLength = 4;

    private readonly int _etalonLength, _symbolsPerByte;
    private readonly (int Position, int Bit)[][] _masks;

    public AssocStegoBmp(AssociativeCodec codec)
    {
        if (!codec.HasKey)
            throw new ArgumentException("У кодека нет ключа (масок).", nameof(codec));
        _etalonLength = codec.EtalonLength;
        _symbolsPerByte = codec.SymbolsPerByte;
        _masks = codec.MaskUnitPositions.Select((positions, i) =>
            positions.Select(p => (p, codec.GetEtalonBit(i, p) ? 1 : 0)).ToArray()).ToArray();
    }

    /// <summary>Наибольшая длина сообщения в байтах.</summary>
    public static int Capacity(int carrierCount, AssociativeCodec codec) =>
        Capacity(carrierCount, codec.SymbolsPerByte * codec.EtalonLength);

    private static int Capacity(int carrierCount, int carriersPerByte) =>
        Math.Max(0, carrierCount / carriersPerByte - HeaderLength);

    public void Embed(BmpPixelCarrier carrier, ReadOnlySpan<byte> message)
    {
        int capacity = Capacity(carrier.CarrierCount, _symbolsPerByte * _etalonLength);
        if (message.Length > capacity)
            throw new InvalidOperationException(
                $"Не хватает носителей: сообщение {message.Length} байт, максимум для изображения {capacity} байт.");

        Span<byte> header = stackalloc byte[HeaderLength];
        BinaryPrimitives.WriteInt32BigEndian(header, message.Length);
        int position = 0;
        Write(carrier, header, ref position);
        Write(carrier, message, ref position);
    }

    /// <summary>Читает сообщение; false, если ключ не подходит или сообщения нет.</summary>
    public bool TryExtract(BmpPixelCarrier carrier, out byte[] message)
    {
        message = [];
        int capacity = Capacity(carrier.CarrierCount, _symbolsPerByte * _etalonLength);
        if (carrier.CarrierCount < HeaderLength * _symbolsPerByte * _etalonLength)
            return false;

        int position = 0;
        var header = new byte[HeaderLength];
        if (!TryRead(carrier, header, ref position))
            return false;
        uint length = BinaryPrimitives.ReadUInt32BigEndian(header);
        if (length > capacity)
            return false;

        var result = new byte[length];
        if (!TryRead(carrier, result, ref position))
            return false;
        message = result;
        return true;
    }

    /// <summary>Записывает байты без длины, начиная с носителя <paramref name="start"/>, и сдвигает его.</summary>
    internal void Write(BmpPixelCarrier carrier, ReadOnlySpan<byte> data, ref int start)
    {
        foreach (byte value in data)
        {
            if (_symbolsPerByte == 2)
            {
                WriteSymbol(carrier, value >> 4, ref start);
                WriteSymbol(carrier, value & 0x0F, ref start);
            }
            else
            {
                WriteSymbol(carrier, value, ref start);
            }
        }
    }

    private void WriteSymbol(BmpPixelCarrier carrier, int symbol, ref int start)
    {
        foreach (var (position, bit) in _masks[symbol])
            carrier.SetBit(start + position, bit);
        start += _etalonLength;
    }

    /// <summary>Читает байты, записанные <see cref="Write"/>. Повреждённый символ читается как другой символ.</summary>
    internal byte[] Read(BmpPixelCarrier carrier, int count, ref int start)
    {
        var data = new byte[count];
        TryRead(carrier, data, ref start);
        return data;
    }

    private bool TryRead(BmpPixelCarrier carrier, byte[] data, ref int start)
    {
        for (int i = 0; i < data.Length; i++)
        {
            int high = _symbolsPerByte == 2 ? ReadSymbol(carrier, ref start) : 0;
            int low = ReadSymbol(carrier, ref start);
            if (high < 0 || low < 0)
                return false;
            data[i] = (byte)((high << 4) | low);
        }
        return true;
    }

    private int ReadSymbol(BmpPixelCarrier carrier, ref int start)
    {
        int offset = start;
        start += _etalonLength;
        return Array.FindIndex(_masks, mask => mask.All(m => carrier.GetBit(offset + m.Position) == m.Bit));
    }
}
