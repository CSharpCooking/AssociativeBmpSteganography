using System.Numerics;

namespace AssociativeProtection;

/// <summary>
/// 256 эталонов длиной 255 бит: по одному на каждое значение байта.
/// Бит эталона v в позиции p равен чётности (v AND (p + 1)), то есть эталоны
/// являются словами симплексного кода [255, 8, 128].
/// </summary>
/// <remarks>
/// Каждая позиция делит набор пополам (128 и 128), и каждое следующее дихотомическое
/// разбиение тоже делит подмножество пополам. Поэтому у каждой маски ровно 8 позиций,
/// это минимум для 256 символов. Любые два эталона различаются ровно в 128 позициях.
/// Все позиции равноправны (их переставляют линейные замены v), поэтому при случайных
/// ключах биты масок распределяются по длине эталона равномерно, без всплесков.
/// </remarks>
public static class ByteEtalons
{
    public const int Length = 255;

    public static IReadOnlyList<string> All { get; } = Enumerable.Range(0, 256)
        .Select(v => string.Concat(Enumerable.Range(1, Length).Select(f => BitOperations.PopCount((uint)(v & f)) % 2)))
        .ToArray();
}
