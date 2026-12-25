using AssociativeProtection;
using AssociativeBmp;
using Port = AssociativeBmp;
using Xunit;

public class BmpFileProtectorTests
{
    private static readonly ProtectionKey Key = ProtectionKey.Create();
    private static readonly byte[] Cover = TestBmp.Create(300, 200);

    [Theory]
    [InlineData(301, 201, 24, 0, null, Port.CarrierMode.Matching)]
    [InlineData(301, -201, 24, 0, 0, Port.CarrierMode.Matching)]
    [InlineData(300, 201, 32, 0, 255, Port.CarrierMode.Matching)]
    [InlineData(301, -201, 32, 3, null, Port.CarrierMode.Matching)]
    [InlineData(301, 201, 24, 0, null, Port.CarrierMode.Replacement)]
    public void RoundTrip_ChangesColorBytesByOne(int width, int height, int bits, int compression, int? fill, Port.CarrierMode mode)
    {
        var source = TestBmp.Create(width, height, bits, compression, fill);
        var secret = new HiddenFile("секрет.bin", TestBmp.Data(100));
        var result = BmpFileProtector.Embed(source, secret, Key, mode);

        var restored = BmpFileProtector.Extract(result.Bmp, Key);
        Assert.Equal(secret.Name, restored.Name);
        Assert.Equal(secret.Data, restored.Data);

        int offset = compression == 3 ? 66 : 54, stride = TestBmp.Stride(width, bits), changed = 0;
        Assert.Equal(source.Length, result.Bmp.Length);
        for (int i = 0; i < source.Length; i++)
        {
            if (source[i] == result.Bmp[i]) continue;
            changed++;
            int column = (i - offset) % stride;
            Assert.True(i >= offset && column < width * bits / 8, "Изменён заголовок или выравнивание.");
            Assert.True(bits == 24 || column % 4 != 3, "Изменён альфа-канал.");
            Assert.Equal(1, Math.Abs(source[i] - result.Bmp[i]));
        }
        Assert.Equal(result.ChangedCount, changed);
    }

    [Fact]
    public void Capacity_ExactFitWorks_OneMoreByteFails()
    {
        int capacity = BmpFileProtector.Capacity(300 * 200 * 3);
        Assert.Equal(300 * 200 * 3 / 516 - 4 - 51, capacity);
        var data = TestBmp.Data(capacity - 1);
        Assert.Equal(data, BmpFileProtector.Extract(BmpFileProtector.Embed(Cover, new("x", data), Key).Bmp, Key).Data);
        Assert.Throws<InvalidOperationException>(() => BmpFileProtector.Embed(Cover, new("x", TestBmp.Data(capacity)), Key));
    }

    [Fact]
    public void EmptyAndCompressibleData()
    {
        foreach (var data in new[] { [], new byte[100_000] })
            Assert.Equal(data, BmpFileProtector.Extract(BmpFileProtector.Embed(Cover, new("x", data), Key).Bmp, Key).Data);
    }

    [Fact]
    public void WrongKeyCleanAndDamagedImages_AreRejected()
    {
        var stego = BmpFileProtector.Embed(Cover, new("x", TestBmp.Data(100)), Key).Bmp;
        Assert.Throws<ProtectionIntegrityException>(() => BmpFileProtector.Extract(Cover, Key));
        for (int i = 0; i < 10; i++)
            Assert.Throws<ProtectionIntegrityException>(() => BmpFileProtector.Extract(stego, ProtectionKey.Create()));
        for (int i = 54; i < stego.Length; i += 7) stego[i] ^= 1;
        Assert.Throws<ProtectionIntegrityException>(() => BmpFileProtector.Extract(stego, Key));
        Assert.Throws<ProtectionIntegrityException>(() => BmpFileProtector.Extract(TestBmp.Create(10, 10), Key));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(300)]
    [InlineData(100_003)]
    public void Permutation_IsBijection(int count)
    {
        var permutation = new Port.IndexPermutation(count, "x");
        Assert.Equal(count, Enumerable.Range(0, count).Select(permutation.Map).Where(i => i >= 0 && i < count).Distinct().Count());
    }

    [Fact]
    public void UnsupportedFiles_AreRejected()
    {
        var palette = TestBmp.Create(10, 10); palette[28] = 8;
        var rle = TestBmp.Create(10, 10); rle[30] = 1;
        var hugeWidth = TestBmp.Create(10, 10); hugeWidth[21] = 0x7F;
        foreach (var bad in new[] { palette, rle, hugeWidth, TestBmp.Create(10, 10)[..^1], new byte[100], [] })
            Assert.Throws<InvalidDataException>(() => new AssociativeBmp.BmpPixelCarrier(bad, "x"));
    }
}
