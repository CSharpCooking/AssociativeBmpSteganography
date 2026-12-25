using Xunit;
using Port = AssociativeBmp;

public class BmpPixelCarrierTests
{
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
