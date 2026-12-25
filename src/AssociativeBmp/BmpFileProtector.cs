using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using AssociativeProtection;

namespace AssociativeBmp;

/// <summary>Скрываемый файл: имя и содержимое.</summary>
public sealed record HiddenFile(string Name, byte[] Data);

/// <summary>Результат встраивания.</summary>
public sealed record EmbedResult(byte[] Bmp, int CarrierCount, int ChangedCount);

/// <summary>
/// Скрытие файла в BMP. Сообщение для <see cref="AssocStegoBmp"/>:
/// Nonce (16) | гамма(признак сжатия, длина имени, имя, данные) | HMAC-SHA256 (32).
/// Этого слоя в AssocStegoBmp.linq нет. Пароль перестановки выводится из файла ключа.
/// </summary>
public static class BmpFileProtector
{
    private const int NonceLength = KeyedGamma.CounterLength;
    private const int MacLength = 32;
    private const int PrefixLength = 3; // признак сжатия (1), длина имени (2)

    /// <summary>Сколько байт (имя и данные после сжатия) помещается в изображение.</summary>
    public static int Capacity(int carrierCount, AssociativeCodec codec) =>
        Math.Max(0, AssocStegoBmp.Capacity(carrierCount, codec) - NonceLength - PrefixLength - MacLength);

    public static EmbedResult Embed(byte[] bmp, HiddenFile file, ProtectionKey key, CarrierMode mode = CarrierMode.Matching)
    {
        var name = Encoding.UTF8.GetBytes(file.Name);
        if (name.Length > ushort.MaxValue)
            throw new ArgumentException("Слишком длинное имя файла.", nameof(file));

        var packed = Compress(file.Data);
        bool compressed = packed.Length < file.Data.Length;
        var data = compressed ? packed : file.Data;

        var carrier = new BmpPixelCarrier(bmp, CarrierPassword(key), mode);
        int capacity = Capacity(carrier.CarrierCount, key.Codec);
        long needed = (long)name.Length + data.Length;
        if (needed > capacity)
            throw new InvalidOperationException(
                $"Данные не помещаются: нужно {needed} байт (с именем, после сжатия), вместимость изображения {capacity} байт.");

        var message = new byte[NonceLength + PrefixLength + needed + MacLength];
        var nonce = message.AsSpan(0, NonceLength);
        var body = message.AsSpan(NonceLength..^MacLength);
        RandomNumberGenerator.Fill(nonce);
        body[0] = (byte)(compressed ? 1 : 0);
        BinaryPrimitives.WriteUInt16LittleEndian(body[1..], (ushort)name.Length);
        name.CopyTo(body[PrefixLength..]);
        data.CopyTo(body[(PrefixLength + name.Length)..]);
        key.ApplyGamma(nonce, body);
        Mac(key, "associative-bmp/2 data", message.AsSpan(..^MacLength)).CopyTo(message.AsSpan(^MacLength));

        new AssocStegoBmp(key.Codec).Embed(carrier, message);
        return new EmbedResult(carrier.ToArray(), carrier.CarrierCount, carrier.ChangedCount);
    }

    /// <exception cref="ProtectionIntegrityException">Данных нет, они изменены или ключ не подходит.</exception>
    public static HiddenFile Extract(byte[] bmp, ProtectionKey key)
    {
        var carrier = new BmpPixelCarrier(bmp, CarrierPassword(key));
        if (!new AssocStegoBmp(key.Codec).TryExtract(carrier, out var message) ||
            message.Length < NonceLength + PrefixLength + MacLength ||
            !CryptographicOperations.FixedTimeEquals(
                message.AsSpan(^MacLength), Mac(key, "associative-bmp/2 data", message.AsSpan(..^MacLength))))
            throw new ProtectionIntegrityException(
                "Скрытые данные не найдены: ключ не подходит, данные повреждены или в изображении ничего нет.");

        var body = message[NonceLength..^MacLength];
        key.ApplyGamma(message.AsSpan(0, NonceLength), body);
        int dataStart = PrefixLength + BinaryPrimitives.ReadUInt16LittleEndian(body.AsSpan(1));
        var data = body[dataStart..];
        return new HiddenFile(Encoding.UTF8.GetString(body[PrefixLength..dataStart]), body[0] == 1 ? Decompress(data) : data);
    }

    private static string CarrierPassword(ProtectionKey key) =>
        Convert.ToHexString(Mac(key, "associative-bmp/2 carriers", []));

    private static byte[] Mac(ProtectionKey key, string purpose, ReadOnlySpan<byte> data)
    {
        using var mac = key.CreateMac();
        mac.AppendData(Encoding.ASCII.GetBytes(purpose));
        mac.AppendData(data);
        return mac.GetHashAndReset();
    }

    private static byte[] Compress(byte[] data)
    {
        using var output = new MemoryStream();
        using (var brotli = new BrotliStream(output, CompressionLevel.SmallestSize))
            brotli.Write(data);
        return output.ToArray();
    }

    private static byte[] Decompress(byte[] data)
    {
        using var brotli = new BrotliStream(new MemoryStream(data), CompressionMode.Decompress);
        using var output = new MemoryStream();
        brotli.CopyTo(output);
        return output.ToArray();
    }
}
