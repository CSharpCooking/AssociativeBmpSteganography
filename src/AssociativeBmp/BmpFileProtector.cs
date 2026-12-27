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
/// Скрытие файла в BMP. По порядку в изображение записываются:
/// <list type="number">
/// <item>случайная соль (16 байт) в 5 копиях, в места, которые определяет только ключ;</item>
/// <item>длина сообщения (4 байта) в 5 копиях;</item>
/// <item>сообщение: признак сжатия, длина имени, имя, данные | HMAC-SHA256 (32).</item>
/// </list>
/// </summary>
/// <remarks>
/// Порядок обхода носителей для длины и сообщения выводится из ключа и соли, поэтому он разный для каждого
/// изображения. Каждый байт соли и длины восстанавливается голосованием: ошибки в двух копиях из пяти не мешают.
/// По желанию на сообщение накладывается гамма AES-256-CTR (соль служит начальным значением счётчика)
/// и добавляется код Рида–Соломона. Признаки того и другого записаны в старших битах длины.
/// </remarks>
public static class BmpFileProtector
{
    private const int Copies = 5;
    private const int SaltLength = KeyedGamma.CounterLength;
    private const int HeaderLength = 4;
    private const int MacLength = 32;
    private const int PrefixLength = 3; // признак сжатия (1), длина имени (2)

    // Старшие биты длины. Версия 1.0.0 накладывала гамму всегда и второго признака не знала,
    // поэтому он отмечает отсутствие гаммы: так её изображения остаются читаемыми.
    private const uint ReedSolomonFlag = 0x80000000;
    private const uint NoGammaFlag = 0x40000000;

    /// <summary>Сколько байт (имя и данные после сжатия) помещается в изображение.</summary>
    public static int Capacity(int carrierCount, AssociativeCodec codec, bool reedSolomon = false) =>
        Math.Max(0, MessageCapacity(carrierCount, codec, reedSolomon) - PrefixLength - MacLength);

    /// <summary>Наибольшая длина сообщения вместе с HMAC; отрицательна, если не помещаются соль и длина.</summary>
    private static int MessageCapacity(int carrierCount, AssociativeCodec codec, bool reedSolomon)
    {
        int bytes = carrierCount / CarriersPerByte(codec) - Copies * (SaltLength + HeaderLength);
        return reedSolomon && bytes > 0 ? ReedSolomon.DataLength(bytes) : bytes;
    }

    private static int CarriersPerByte(AssociativeCodec codec) => codec.SymbolsPerByte * codec.EtalonLength;

    /// <param name="reedSolomon">Добавить код Рида–Соломона. При извлечении он определяется сам.</param>
    /// <param name="gamma">Зашифровать сообщение гаммой AES-256-CTR. При извлечении определяется само.</param>
    public static EmbedResult Embed(byte[] bmp, HiddenFile file, ProtectionKey key,
        CarrierMode mode = CarrierMode.Matching, bool reedSolomon = false, bool gamma = false)
    {
        var name = Encoding.UTF8.GetBytes(file.Name);
        if (name.Length > ushort.MaxValue)
            throw new ArgumentException("Слишком длинное имя файла.", nameof(file));

        var packed = Compress(file.Data);
        bool compressed = packed.Length < file.Data.Length;
        var data = compressed ? packed : file.Data;

        var carrier = new BmpPixelCarrier(bmp, OrderPassword(key, "salt"), mode);
        int capacity = Capacity(carrier.CarrierCount, key.Codec, reedSolomon);
        long needed = (long)name.Length + data.Length;
        if (needed > capacity)
            throw new InvalidOperationException(
                $"Данные не помещаются: нужно {needed} байт (с именем, после сжатия), вместимость изображения {capacity} байт.");

        var salt = RandomNumberGenerator.GetBytes(SaltLength);
        var message = new byte[PrefixLength + needed + MacLength];
        var body = message.AsSpan(..^MacLength);
        body[0] = (byte)(compressed ? 1 : 0);
        BinaryPrimitives.WriteUInt16LittleEndian(body[1..], (ushort)name.Length);
        name.CopyTo(body[PrefixLength..]);
        data.CopyTo(body[(PrefixLength + name.Length)..]);
        if (gamma)
            key.ApplyGamma(salt, body);
        Mac(key, gamma ? GammaDataPurpose : PlainDataPurpose, salt, body).CopyTo(message.AsSpan(^MacLength));

        var stego = new AssocStegoBmp(key.Codec);
        int position = 0;
        for (int i = 0; i < Copies; i++)
            stego.Write(carrier, salt, ref position);
        carrier.SetMessageOrder(position, OrderPassword(key, "message"), salt);

        var header = new byte[HeaderLength];
        BinaryPrimitives.WriteUInt32BigEndian(header, (uint)message.Length |
            (reedSolomon ? ReedSolomonFlag : 0) | (gamma ? 0 : NoGammaFlag));
        for (int i = 0; i < Copies; i++)
            stego.Write(carrier, header, ref position);
        stego.Write(carrier, reedSolomon ? ReedSolomon.Encode(message) : message, ref position);
        return new EmbedResult(carrier.ToArray(), carrier.CarrierCount, carrier.ChangedCount);
    }

    /// <exception cref="ProtectionIntegrityException">Данных нет, они изменены или ключ не подходит.</exception>
    public static HiddenFile Extract(byte[] bmp, ProtectionKey key) =>
        TryExtract(bmp, key) ?? TryExtractUnsalted(bmp, key) ?? throw new ProtectionIntegrityException(
            "Скрытые данные не найдены: ключ не подходит, данные повреждены или в изображении ничего нет.");

    private static HiddenFile? TryExtract(byte[] bmp, ProtectionKey key)
    {
        var carrier = new BmpPixelCarrier(bmp, OrderPassword(key, "salt"));
        if (MessageCapacity(carrier.CarrierCount, key.Codec, false) < 0)
            return null;

        var stego = new AssocStegoBmp(key.Codec);
        int position = 0;
        if (Vote(stego.Read(carrier, Copies * SaltLength, ref position)) is not { } salt)
            return null;
        carrier.SetMessageOrder(position, OrderPassword(key, "message"), salt);
        if (Vote(stego.Read(carrier, Copies * HeaderLength, ref position)) is not { } header)
            return null;

        uint value = BinaryPrimitives.ReadUInt32BigEndian(header);
        bool reedSolomon = (value & ReedSolomonFlag) != 0;
        bool gamma = (value & NoGammaFlag) == 0;
        uint length = value & ~(ReedSolomonFlag | NoGammaFlag);
        if (length > MessageCapacity(carrier.CarrierCount, key.Codec, reedSolomon))
            return null;

        var message = reedSolomon
            ? ReedSolomon.Decode(stego.Read(carrier, ReedSolomon.EncodedLength((int)length), ref position), out _, out _)
            : stego.Read(carrier, (int)length, ref position);
        return Open(key, gamma ? GammaDataPurpose : PlainDataPurpose, gamma, salt, message);
    }

    /// <summary>Читает изображения первой версии программы: без соли, Nonce (16) стоит в начале сообщения.</summary>
    private static HiddenFile? TryExtractUnsalted(byte[] bmp, ProtectionKey key)
    {
        var carrier = new BmpPixelCarrier(bmp, Convert.ToHexString(Mac(key, "associative-bmp/2 carriers", [], [])));
        return new AssocStegoBmp(key.Codec).TryExtract(carrier, out var message) && message.Length >= SaltLength
            ? Open(key, "associative-bmp/2 data", true, message[..SaltLength], message[SaltLength..])
            : null;
    }

    /// <summary>Проверяет HMAC, снимает гамму и сжатие; null, если HMAC не сошёлся.</summary>
    private static HiddenFile? Open(ProtectionKey key, string purpose, bool gamma, byte[] salt, byte[] message)
    {
        if (message.Length < PrefixLength + MacLength ||
            !CryptographicOperations.FixedTimeEquals(
                message.AsSpan(^MacLength..), Mac(key, purpose, salt, message.AsSpan(..^MacLength))))
            return null;

        var body = message[..^MacLength];
        if (gamma)
            key.ApplyGamma(salt, body);
        int dataStart = PrefixLength + BinaryPrimitives.ReadUInt16LittleEndian(body.AsSpan(1));
        var data = body[dataStart..];
        return new HiddenFile(Encoding.UTF8.GetString(body[PrefixLength..dataStart]), body[0] == 1 ? Decompress(data) : data);
    }

    /// <summary>
    /// Восстанавливает данные по копиям, записанным подряд: для каждого байта берётся значение,
    /// совпавшее в большинстве копий. null, если большинства нет: ключ не подходит или повреждений слишком много.
    /// </summary>
    private static byte[]? Vote(byte[] copies)
    {
        var result = new byte[copies.Length / Copies];
        for (int i = 0; i < result.Length; i++)
        {
            var winner = Enumerable.Range(0, Copies).GroupBy(c => copies[c * result.Length + i]).MaxBy(g => g.Count())!;
            if (winner.Count() <= Copies / 2)
                return null;
            result[i] = winner.Key;
        }
        return result;
    }

    // Разные назначения HMAC: подмена признака гаммы обнаруживается так же, как подмена данных.
    private const string GammaDataPurpose = "associative-bmp/3 data";
    private const string PlainDataPurpose = "associative-bmp/3 plain data";

    /// <summary>Из чего выводится порядок обхода: своё значение для соли и для остальных данных.</summary>
    internal static string OrderPassword(ProtectionKey key, string part) =>
        Convert.ToHexString(Mac(key, $"associative-bmp/3 {part} order", [], []));

    private static byte[] Mac(ProtectionKey key, string purpose, ReadOnlySpan<byte> salt, ReadOnlySpan<byte> data)
    {
        using var mac = key.CreateMac();
        mac.AppendData(Encoding.ASCII.GetBytes(purpose));
        mac.AppendData(salt);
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
