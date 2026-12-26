using AssociativeBmp;
using Xunit;

public class ReedSolomonTests
{
    [Fact]
    public void UpTo16ErrorsPerBlock_AreCorrected()
    {
        var random = new Random(7);
        for (int length = 0; length < 700; length++)
        {
            var message = TestBmp.Data(length);
            var encoded = ReedSolomon.Encode(message);
            Assert.Equal(ReedSolomon.EncodedLength(length), encoded.Length);
            int errors = Damage(encoded, random, 16);
            Assert.Equal(message, ReedSolomon.Decode(encoded, out int corrected, out int failedBlocks));
            Assert.Equal((errors, 0), (corrected, failedBlocks));
        }
    }

    [Fact]
    public void MoreErrors_AreReported()
    {
        var encoded = ReedSolomon.Encode(TestBmp.Data(446));
        Damage(encoded, new Random(7), 17);
        ReedSolomon.Decode(encoded, out _, out int failedBlocks);
        Assert.Equal(2, failedBlocks);
    }

    [Fact]
    public void DataLength_IsLargestThatFits()
    {
        for (int length = 1; length < 1000; length++)
        {
            Assert.Equal(length, ReedSolomon.DataLength(ReedSolomon.EncodedLength(length)));
            Assert.True(ReedSolomon.DataLength(ReedSolomon.EncodedLength(length) - 1) < length);
        }
    }

    /// <summary>Портит заданное число разных байтов в каждом блоке из 255.</summary>
    private static int Damage(byte[] encoded, Random random, int errorsPerBlock)
    {
        int count = 0;
        for (int start = 0; start < encoded.Length; start += 255)
            foreach (int i in Enumerable.Range(start, Math.Min(255, encoded.Length - start))
                         .OrderBy(_ => random.Next()).Take(errorsPerBlock))
            {
                encoded[i] ^= (byte)random.Next(1, 256);
                count++;
            }
        return count;
    }
}
