using System.Buffers.Binary;

internal static class TestBmp
{
    public static byte[] Create(int width, int height, int bits = 24, int compression = 0, int? fill = null)
    {
        int offset = compression == 3 ? 66 : 54;
        var file = new byte[offset + Stride(width, bits) * Math.Abs(height)];
        if (fill is { } value) file.AsSpan(offset).Fill((byte)value);
        else new Random(1).NextBytes(file.AsSpan(offset));
        void Int32(int at, int v) => BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(at), v);
        file[0] = (byte)'B'; file[1] = (byte)'M';
        Int32(2, file.Length); Int32(10, offset); Int32(14, 40); Int32(18, width); Int32(22, height);
        file[26] = 1; file[28] = (byte)bits; Int32(30, compression);
        if (compression == 3) { Int32(54, 0xFF0000); Int32(58, 0xFF00); Int32(62, 0xFF); }
        return file;
    }

    public static int Stride(int width, int bits) => (width * bits + 31) / 32 * 4;

    public static byte[] Data(int length)
    {
        var data = new byte[length];
        new Random(7).NextBytes(data);
        return data;
    }
}
