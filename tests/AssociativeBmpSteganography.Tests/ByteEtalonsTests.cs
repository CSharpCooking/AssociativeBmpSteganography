using AssociativeProtection;
using Xunit;

public class ByteEtalonsTests
{
    [Fact]
    public void EveryPosition_SplitsSetInHalf()
    {
        Assert.Equal(256, ByteEtalons.All.Count);
        for (int p = 0; p < ByteEtalons.Length; p++)
            Assert.Equal(128, ByteEtalons.All.Count(e => e[p] == '1'));
    }

    [Fact]
    public void AnyTwoEtalons_DifferInHalfOfPositions()
    {
        for (int i = 0; i < 256; i++)
            for (int j = 0; j < i; j++)
                Assert.Equal(128, ByteEtalons.All[i].Zip(ByteEtalons.All[j]).Count(x => x.First != x.Second));
    }

    [Fact]
    public void EveryMask_HasEightPositions()
    {
        for (int key = 0; key < 20; key++)
        {
            var codec = AssociativeCodec.ForAlphabet(AssociativeCodec.Byte256);
            codec.CreateKey();
            Assert.All(codec.MaskUnitPositions, mask => Assert.Equal(8, mask.Count));
        }
    }

    [Theory]
    [InlineData(AssociativeCodec.Hex16, 66)]
    [InlineData(AssociativeCodec.Byte256, 32)]
    public void Codec_RestoresEveryByte(string alphabet, int hiddenByteLength)
    {
        var codec = ProtectionKey.Create(alphabet).Codec;
        var data = Enumerable.Range(0, 256).Select(i => (byte)i).ToArray();
        var hidden = codec.Hide(data);
        Assert.Equal(256 * hiddenByteLength, hidden.Length);
        Assert.Equal(data, codec.Disclose(hidden));
    }

    [Theory]
    [InlineData(AssociativeCodec.Hex16)]
    [InlineData(AssociativeCodec.Byte256)]
    public void KeyFile_KeepsEtalonSet(string alphabet)
    {
        var path = Path.GetTempFileName();
        try
        {
            var key = ProtectionKey.Create(alphabet);
            var file = ProtectionKeyFile.FromKey(key);
            file.Encrypt("пароль", iterations: 1000);
            file.Save(path);
            var loaded = ProtectionKeyFile.LoadKey(path, "пароль");
            Assert.Equal(alphabet, loaded.Codec.Alphabet);
            Assert.Equal(key.Codec.MaskUnitPositions, loaded.Codec.MaskUnitPositions);
        }
        finally { File.Delete(path); }
    }
}
