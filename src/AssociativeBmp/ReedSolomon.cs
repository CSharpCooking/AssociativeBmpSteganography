namespace AssociativeBmp;

/// <summary>
/// Код Рида–Соломона RS(255, 223) над GF(256): многочлен поля 0x11D, корни a^0..a^31.
/// К каждым 223 байтам (в последнем блоке их может быть меньше) добавляются 32 проверочных;
/// в каждом блоке исправляется до 16 испорченных байтов.
/// </summary>
public static class ReedSolomon
{
    private const int DataBytes = 223, ParityBytes = 32, BlockBytes = DataBytes + ParityBytes;

    private static readonly byte[] _exp = new byte[510];
    private static readonly int[] _log = new int[256];
    private static readonly byte[] _generator;   // коэффициенты от старшей степени, старший равен 1

    static ReedSolomon()
    {
        for (int i = 0, x = 1; i < 255; i++)
        {
            _exp[i] = _exp[i + 255] = (byte)x;
            _log[x] = i;
            x <<= 1;
            if (x > 255) x ^= 0x11D;
        }

        _generator = new byte[] { 1 };
        for (int i = 0; i < ParityBytes; i++)
        {
            var next = new byte[_generator.Length + 1];
            for (int j = 0; j < _generator.Length; j++)
            {
                next[j] ^= _generator[j];
                next[j + 1] ^= Mul(_generator[j], _exp[i]);
            }
            _generator = next;
        }
    }

    private static byte Mul(byte a, byte b) => a == 0 || b == 0 ? (byte)0 : _exp[_log[a] + _log[b]];
    private static byte Div(byte a, byte b) => a == 0 ? (byte)0 : _exp[_log[a] + 255 - _log[b]];

    /// <summary>Длина сообщения вместе с проверочными байтами.</summary>
    public static int EncodedLength(int length) => length + (length + DataBytes - 1) / DataBytes * ParityBytes;

    /// <summary>Наибольшая длина сообщения, которое после кодирования займёт не больше encodedLength.</summary>
    public static int DataLength(int encodedLength)
        => encodedLength / BlockBytes * DataBytes + Math.Max(0, encodedLength % BlockBytes - ParityBytes);

    public static byte[] Encode(byte[] message)
    {
        var result = new List<byte>(EncodedLength(message.Length));
        foreach (byte[] data in message.Chunk(DataBytes))
        {
            // Проверочные байты - остаток от деления data * x^32 на порождающий многочлен.
            var parity = new byte[ParityBytes];
            foreach (byte b in data)
            {
                byte factor = (byte)(b ^ parity[0]);
                for (int i = 0; i < ParityBytes; i++)
                    parity[i] = (byte)((i + 1 < ParityBytes ? parity[i + 1] : 0) ^ Mul(_generator[i + 1], factor));
            }
            result.AddRange(data);
            result.AddRange(parity);
        }
        return result.ToArray();
    }

    /// <summary>Исправляет ошибки. Блоки, где их слишком много, возвращаются как есть.</summary>
    public static byte[] Decode(byte[] encoded, out int corrected, out int failedBlocks)
    {
        corrected = failedBlocks = 0;
        var result = new List<byte>(encoded.Length);
        foreach (byte[] block in encoded.Chunk(BlockBytes))
        {
            int errors = CorrectBlock(block);
            if (errors < 0) failedBlocks++;
            else corrected += errors;
            result.AddRange(block.Take(block.Length - ParityBytes));
        }
        return result.ToArray();
    }

    /// <summary>Исправляет блок на месте. Возвращает число ошибок или -1, если исправить нельзя.</summary>
    private static int CorrectBlock(byte[] block)
    {
        byte[] syndromes = Syndromes(block);
        if (syndromes.All(s => s == 0)) return 0;

        // Алгоритм Берлекэмпа–Месси: многочлен локаторов ошибок, коэффициенты от младшей степени.
        var locator = new byte[ParityBytes + 1];
        var previous = new byte[ParityBytes + 1];
        locator[0] = previous[0] = 1;
        int count = 0, shift = 1;
        byte previousDiscrepancy = 1;
        for (int n = 0; n < ParityBytes; n++)
        {
            byte discrepancy = 0;
            for (int i = 0; i <= count; i++)
                discrepancy ^= Mul(locator[i], syndromes[n - i]);
            if (discrepancy == 0) { shift++; continue; }

            var saved = (byte[])locator.Clone();
            byte factor = Div(discrepancy, previousDiscrepancy);
            for (int i = 0; i + shift <= ParityBytes; i++)
                locator[i + shift] ^= Mul(factor, previous[i]);
            if (2 * count <= n)
            {
                count = n + 1 - count;
                previous = saved;
                previousDiscrepancy = discrepancy;
                shift = 1;
            }
            else shift++;
        }
        if (count > ParityBytes / 2) return -1;

        // Многочлен значений ошибок: syndromes * locator mod x^32.
        var evaluator = new byte[ParityBytes];
        for (int i = 0; i < ParityBytes; i++)
            for (int j = 0; j <= i; j++)
                evaluator[i] ^= Mul(locator[j], syndromes[i - j]);

        // Поиск позиций ошибок (процедура Ченя) и вычисление их значений (алгоритм Форни).
        var corrections = new List<(int index, byte value)>();
        for (int power = 0; power < block.Length; power++)
        {
            byte inverse = _exp[(255 - power) % 255];
            if (Evaluate(locator, inverse) != 0) continue;

            byte derivative = 0;
            for (int i = 1; i <= count; i += 2)
                derivative ^= Mul(locator[i], Power(inverse, i - 1));
            if (derivative == 0) return -1;
            byte value = Mul(_exp[power], Div(Evaluate(evaluator, inverse), derivative));
            corrections.Add((block.Length - 1 - power, value));
        }
        if (corrections.Count != count) return -1;

        foreach (var (index, value) in corrections) block[index] ^= value;
        return count;
    }

    private static byte[] Syndromes(byte[] block)
    {
        var syndromes = new byte[ParityBytes];
        for (int i = 0; i < ParityBytes; i++)
            foreach (byte b in block)
                syndromes[i] = (byte)(Mul(syndromes[i], _exp[i]) ^ b);
        return syndromes;
    }

    private static byte Power(byte x, int n) => _exp[_log[x] * n % 255];

    private static byte Evaluate(byte[] polynomial, byte x)
    {
        byte result = 0;
        for (int i = polynomial.Length - 1; i >= 0; i--)
            result = (byte)(Mul(result, x) ^ polynomial[i]);
        return result;
    }
}
