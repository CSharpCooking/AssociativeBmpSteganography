using AssociativeProtection;
using Xunit;
using Port = AssociativeBmp;

/// <summary>Сверка с исходным скриптом: встроенное одной реализацией читает другая.</summary>
public class ScriptCompatibilityTests : IDisposable
{
    private const string Password = "пароль-перестановки-носителей";
    private readonly string _dir = Directory.CreateTempSubdirectory().FullName;
    private readonly AssociativeCodec _codec = new();
    private readonly AssocStego _script = new(HexEtalons.All.ToArray());

    public ScriptCompatibilityTests()
    {
        _script.CreateKey();
        _codec.LoadKey(_script.MaskUnitPositions);
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Theory]
    [InlineData(151, 101, 24, 0)]
    [InlineData(149, -101, 32, 0)]
    [InlineData(151, 101, 32, 3)]
    public void ReplacementMode_GivesIdenticalFile(int width, int height, int bits, int compression)
    {
        string cover = Path.Combine(_dir, "cover.bmp"), stego = Path.Combine(_dir, "stego.bmp");
        var bmp = TestBmp.Create(width, height, bits, compression);
        File.WriteAllBytes(cover, bmp);
        AssocStegoBmp.Embed(cover, stego, TestBmp.Data(50), _script, Password, CarrierMode.Replacement);

        var carrier = new Port.BmpPixelCarrier(bmp, Password, Port.CarrierMode.Replacement);
        new Port.AssocStegoBmp(_codec).Embed(carrier, TestBmp.Data(50));
        Assert.Equal(File.ReadAllBytes(stego), carrier.ToArray());
    }

    [Fact]
    public void MatchingMode_IsReadableBothWays()
    {
        string cover = Path.Combine(_dir, "cover.bmp"), stego = Path.Combine(_dir, "stego.bmp");
        var bmp = TestBmp.Create(151, 101);
        File.WriteAllBytes(cover, bmp);
        AssocStegoBmp.Embed(cover, stego, TestBmp.Data(50), _script, Password);
        Assert.True(new Port.AssocStegoBmp(_codec).TryExtract(
            new Port.BmpPixelCarrier(File.ReadAllBytes(stego), Password), out var message));
        Assert.Equal(TestBmp.Data(50), message);

        var carrier = new Port.BmpPixelCarrier(bmp, Password);
        new Port.AssocStegoBmp(_codec).Embed(carrier, TestBmp.Data(50));
        File.WriteAllBytes(stego, carrier.ToArray());
        Assert.Equal(TestBmp.Data(50), AssocStegoBmp.Extract(stego, _script, Password));
    }
}
