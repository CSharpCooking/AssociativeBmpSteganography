using System.Buffers.Binary;
using System.Security.Cryptography;

namespace AssociativeBmp;

/// <summary>Способ изменить младший бит байта цвета.</summary>
public enum CarrierMode
{
    /// <summary>Замена младшего бита: значение остаётся в паре {2i, 2i+1}.</summary>
    Replacement,

    /// <summary>LSB matching: ±1 со случайным знаком, парной асимметрии не возникает.</summary>
    Matching,
}

/// <summary>
/// Несжатый BMP (24 или 32 бита) как массив битов-носителей в секретном порядке.
/// Носители: байты B, G, R. Заголовки, выравнивание строк и альфа-канал не меняются.
/// </summary>
public sealed class BmpPixelCarrier
{
    private const int HeadersLength = 54;

    private readonly byte[] _data;
    private readonly int _pixelOffset, _stride, _bytesPerPixel;
    private readonly IndexPermutation _permutation;
    private readonly CarrierMode _mode;

    // Второй порядок обхода: действует для номеров от _messageStart (см. SetMessageOrder).
    private int _messageStart = int.MaxValue;
    private IndexPermutation? _messageOrder;

    public int Width { get; }
    public int Height { get; }
    public int CarrierCount { get; }
    public int ChangedCount { get; private set; }

    public BmpPixelCarrier(byte[] file, string password, CarrierMode mode = CarrierMode.Matching)
    {
        ArgumentNullException.ThrowIfNull(file);
        _data = (byte[])file.Clone();
        _mode = mode;

        if (_data.Length < HeadersLength || _data[0] != 'B' || _data[1] != 'M')
            throw new InvalidDataException("Файл не является BMP.");

        _pixelOffset = Int32(10);
        Width = Int32(18);
        int height = Int32(22); // отрицательная высота: строки сверху вниз
        int bits = BinaryPrimitives.ReadUInt16LittleEndian(_data.AsSpan(28));
        int compression = Int32(30);

        if (Int32(14) < 40)
            throw new InvalidDataException("Неподдерживаемый заголовок BMP (нужен BITMAPINFOHEADER или новее).");
        if (bits != 24 && bits != 32)
            throw new InvalidDataException($"Поддерживаются BMP 24 и 32 бита на пиксель, а здесь {bits}.");
        bool bitFields = compression == 3 && bits == 32;
        if (compression != 0 && !bitFields)
            throw new InvalidDataException("Поддерживаются только несжатые BMP.");
        if (bitFields && (_data.Length < 66 || Int32(54) != 0xFF0000 || Int32(58) != 0xFF00 || Int32(62) != 0xFF))
            throw new InvalidDataException("Поддерживается только порядок каналов BGRA.");
        if (Width <= 0 || height == 0 || height == int.MinValue)
            throw new InvalidDataException("Некорректные размеры изображения.");
        Height = Math.Abs(height);

        long stride = ((long)Width * bits + 31) / 32 * 4;
        if (_pixelOffset < HeadersLength || _pixelOffset + stride * Height > _data.Length)
            throw new InvalidDataException("Файл усечён: массив пикселей короче объявленного.");

        _stride = (int)stride;
        _bytesPerPixel = bits / 8;
        CarrierCount = checked(Width * Height * 3);
        _permutation = new IndexPermutation(CarrierCount, password);
    }

    /// <summary>
    /// Задаёт отдельный порядок для носителей с номерами от <paramref name="start"/>. Он переставляет их
    /// только между собой, поэтому носители с меньшими номерами остаются на месте и не пересекаются с ними.
    /// </summary>
    public void SetMessageOrder(int start, string password, byte[] salt)
    {
        _messageOrder = new IndexPermutation(CarrierCount - start, password, salt);
        _messageStart = start;
    }

    public int GetBit(int index) => _data[Offset(index)] & 1;

    /// <summary>Задаёт бит носителя; совпадающий бит не трогает.</summary>
    public void SetBit(int index, int bit)
    {
        ref byte value = ref _data[Offset(index)];
        if ((value & 1) == bit) return;

        value = _mode == CarrierMode.Replacement ? (byte)(value ^ 1)
            : value == 0 ? (byte)1
            : value == 255 ? (byte)254
            : (byte)(value + (RandomNumberGenerator.GetInt32(2) == 0 ? -1 : 1));
        ChangedCount++;
    }

    public byte[] ToArray() => (byte[])_data.Clone();

    private int Offset(int index)
    {
        if (index >= _messageStart)
            index = _messageStart + _messageOrder!.Map(index - _messageStart);
        int carrier = _permutation.Map(index);
        int pixel = carrier / 3, channel = carrier % 3;
        return _pixelOffset + pixel / Width * _stride + pixel % Width * _bytesPerPixel + channel;
    }

    private int Int32(int offset) => BinaryPrimitives.ReadInt32LittleEndian(_data.AsSpan(offset));
}
