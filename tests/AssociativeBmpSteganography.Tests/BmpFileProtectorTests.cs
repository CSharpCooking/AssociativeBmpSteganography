using AssociativeProtection;
using AssociativeBmp;
using Port = AssociativeBmp;
using Xunit;

/// <summary>Все проверки выполняются для обоих наборов эталонов.</summary>
public class Hex16FileProtectorTests() : BmpFileProtectorTests(AssociativeCodec.Hex16, carriersPerByte: 516);

public class Byte256FileProtectorTests() : BmpFileProtectorTests(AssociativeCodec.Byte256, carriersPerByte: 255);

public abstract class BmpFileProtectorTests(string alphabet, int carriersPerByte)
{
    private readonly ProtectionKey Key = ProtectionKey.Create(alphabet);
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
        int capacity = BmpFileProtector.Capacity(300 * 200 * 3, Key.Codec);
        Assert.Equal(300 * 200 * 3 / carriersPerByte - 5 * (16 + 4) - 35, capacity);
        var data = TestBmp.Data(capacity - 1);
        Assert.Equal(data, BmpFileProtector.Extract(BmpFileProtector.Embed(Cover, new("x", data), Key).Bmp, Key).Data);
        Assert.Throws<InvalidOperationException>(() => BmpFileProtector.Embed(Cover, new("x", TestBmp.Data(capacity)), Key));
    }

    [Fact]
    public void ReedSolomon_ExactFitWorks_OneMoreByteFails()
    {
        int capacity = BmpFileProtector.Capacity(300 * 200 * 3, Key.Codec, reedSolomon: true);
        var data = TestBmp.Data(capacity - 1);
        var stego = BmpFileProtector.Embed(Cover, new("x", data), Key, reedSolomon: true).Bmp;
        Assert.Equal(data, BmpFileProtector.Extract(stego, Key).Data);
        Assert.Throws<InvalidOperationException>(
            () => BmpFileProtector.Embed(Cover, new("x", TestBmp.Data(capacity)), Key, reedSolomon: true));
    }

    [Fact]
    public void ReedSolomon_RestoresDamagedImage()
    {
        var data = TestBmp.Data(100);
        var stego = BmpFileProtector.Embed(Cover, new("x", data), Key, reedSolomon: true).Bmp;
        for (int i = 54; i < stego.Length; i += 1000) stego[i] ^= 1;
        Assert.Equal(data, BmpFileProtector.Extract(stego, Key).Data);
    }

    [Theory]
    [InlineData(2, true)]
    [InlineData(3, false)]
    public void Salt_SurvivesLossOfTwoCopies(int lostCopies, bool readable)
    {
        var data = TestBmp.Data(20);
        var stego = BmpFileProtector.Embed(Cover, new("x", data), Key).Bmp;
        // Копии соли занимают первые носители в порядке, который определяет только ключ.
        var order = new Port.IndexPermutation(300 * 200 * 3, BmpFileProtector.OrderPassword(Key, "salt"));
        for (int i = 0; i < lostCopies * 16 * carriersPerByte; i++)
            stego[54 + order.Map(i)] ^= 1; // ширина 300 кратна 4: выравнивания в строках нет
        if (readable)
            Assert.Equal(data, BmpFileProtector.Extract(stego, Key).Data);
        else
            Assert.Throws<ProtectionIntegrityException>(() => BmpFileProtector.Extract(stego, Key));
    }

    [Fact]
    public void SameInput_GivesDifferentCarrierOrder()
    {
        var secret = new HiddenFile("x", TestBmp.Data(100));
        var changed = Enumerable.Range(0, 2).Select(_ => BmpFileProtector.Embed(Cover, secret, Key).Bmp)
            .Select(bmp => Enumerable.Range(0, bmp.Length).Where(i => bmp[i] != Cover[i]).ToHashSet()).ToArray();
        int common = changed[0].Count(changed[1].Contains);
        Assert.True(common < changed[0].Count / 4, $"Совпало {common} из {changed[0].Count} изменённых байтов.");
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void Gamma_IsOptionalAndDetected(bool gamma, bool reedSolomon)
    {
        var secret = new HiddenFile("имя.bin", TestBmp.Data(100));
        var stego = BmpFileProtector.Embed(Cover, secret, Key, reedSolomon: reedSolomon, gamma: gamma).Bmp;
        var restored = BmpFileProtector.Extract(stego, Key);
        Assert.Equal(secret.Name, restored.Name);
        Assert.Equal(secret.Data, restored.Data);

        // Сообщение в том виде, в котором оно лежит в изображении.
        var carrier = new Port.BmpPixelCarrier(stego, BmpFileProtector.OrderPassword(Key, "salt"));
        var raw = new Port.AssocStegoBmp(Key.Codec);
        int position = 0;
        var salt = raw.Read(carrier, 5 * 16, ref position)[..16];
        carrier.SetMessageOrder(position, BmpFileProtector.OrderPassword(Key, "message"), salt);
        raw.Read(carrier, 5 * 4, ref position);
        bool isOpen = raw.Read(carrier, 150, ref position).AsSpan().IndexOf(secret.Data) >= 0;
        Assert.Equal(!gamma, isOpen);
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
            Assert.Throws<ProtectionIntegrityException>(() => BmpFileProtector.Extract(stego, ProtectionKey.Create(alphabet)));
        for (int i = 54; i < stego.Length; i += 7) stego[i] ^= 1;
        Assert.Throws<ProtectionIntegrityException>(() => BmpFileProtector.Extract(stego, Key));
        Assert.Throws<ProtectionIntegrityException>(() => BmpFileProtector.Extract(TestBmp.Create(10, 10), Key));
    }
}

public class PreviousVersionsTests
{
    /// <summary>v1.bmp создан до появления соли, v1.0.0.bmp выпуском 1.0.0 (соль и гамма).</summary>
    [Theory]
    [InlineData("v1.bmp", "old.txt", "Создано первой версией")]
    [InlineData("v1.0.0.bmp", "v100.txt", "Создано версией 1.0.0")]
    public void OldImages_AreStillReadable(string image, string name, string text)
    {
        var data = Path.Combine(AppContext.BaseDirectory, "Data");
        var key = ProtectionKeyFile.LoadKey(Path.Combine(data, "v1-key.json"));
        var hidden = BmpFileProtector.Extract(File.ReadAllBytes(Path.Combine(data, image)), key);
        Assert.Equal(name, hidden.Name);
        Assert.Equal(text, System.Text.Encoding.UTF8.GetString(hidden.Data));
    }
}
