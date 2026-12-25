<Query Kind="Program">
  <NuGetReference>BitVector</NuGetReference>
  <Namespace>BitVectorLib</Namespace>
  <Namespace>System.Security.Cryptography</Namespace>
  <Namespace>System.Collections.Concurrent</Namespace>
  <Namespace>System.Threading.Tasks</Namespace>
</Query>

// =============================================================================
//  AssocStegoBmp.linq
//  Встраивание ассоциативных стего-контейнеров в BMP-изображение методом
//  замены наименее значащего бита (LSB) пиксельных байтов.
//
//  Принцип. HideEtalon имеет вид  container ^ ((container ^ etalon) & mask)
//  и принудительно выставляет только позиции маски. Поэтому контейнером служит
//  СОБСТВЕННАЯ LSB-плоскость изображения, а меняются лишь те 3..6 позиций маски,
//  где текущий младший бит не совпал с эталоном: в среднем 4,37 бита на байт
//  сообщения при 516 задействованных носителях — плотность изменений 0,85 %.
//  Классический LSB переписывает всю LSB-плоскость равномерным шумом; здесь она
//  остаётся естественной более чем на 99 %.
//
//  Носитель — один цветовой байт одного пикселя; из него читается и в нём
//  правится единственный бит, нулевой. Пиксель 24 bpp даёт три носителя (B, G, R).
//  BMP — формат без потерь, поэтому носителем может быть любой пиксельный байт:
//  отбор по величине не нужен, множество носителей инвариантно относительно
//  встраивания. Обратная сторона — в пространственной области работают RS-анализ
//  и SPA; они снимаются режимом LSB matching (см. CarrierMode).
// =============================================================================

void Main()
{
	string[] etalons = {
	new string("111111111111111111111111111111111111111111111111111111111111111111111111111111111111111111111111111111111111111111111111111111111111111111111111111111111111111111111111111111000000000000000000000000000000000000000000000000000000000000000000000000000000000000".Reverse().ToArray()),
	new string("100000000000000000000000000001000000000000000000000000000000000000000000000000000000000111111111111111111111111111111000000000000000000000000000000000000000000000000000000000111111111111111111111111111100000000000000000000000000001111111111111111111111111111".Reverse().ToArray()),
	new string("100000000000000000000000000001000000000000000000000000000000000000000000000000000000000111111111111111111111111111111000000000000000000000000000001111111111111111111111111111111111111111111111111111111100000000000000000000000000001111111111111111111111111111".Reverse().ToArray()),
	new string("100000000000000000000000000001000000000000000000000000000000000000000000000000000000000100000000000000000000000000001000000000000000000000000000000000000000000000000000000000111111111111111111111111111111111111111111111111111111111111111111111111111111111111".Reverse().ToArray()),
	new string("100000000000000000000000000001111111111111111111111111111110000000000000000000000000000111111111111111111111111111111000000000000000000000000000000000000000000000000000000000111111111111111111111111111111111111111111111111111111110000000000000000000000000000".Reverse().ToArray()),
	new string("100000000000000000000000000001111111111111111111111111111111111111111111111111111111111100000000000000000000000000001111111111111111111111111111111111111111111111111111111111000000000000000000000000000011111111111111111111111111110000000000000000000000000000".Reverse().ToArray()),
	new string("111111111111111111111111111111000000000000000000000000000000000000000000000000000000000100000000000000000000000000001111111111111111111111111111111111111111111111111111111111000000000000000000000000000011111111111111111111111111111111111111111111111111111111".Reverse().ToArray()),
	new string("100000000000000000000000000001111111111111111111111111111111111111111111111111111111111111111111111111111111111111111000000000000000000000000000000000000000000000000000000000111111111111111111111111111100000000000000000000000000000000000000000000000000000000".Reverse().ToArray()),
	new string("111111111111111111111111111111111111111111111111111111111111111111111111111111111111111100000000000000000000000000001111111111111111111111111111111111111111111111111111111111000000000000000000000000000011111111111111111111111111111111111111111111111111111111".Reverse().ToArray()),
	new string("100000000000000000000000000001000000000000000000000000000000000000000000000000000000000111111111111111111111111111111000000000000000000000000000000000000000000000000000000000111111111111111111111111111111111111111111111111111111111111111111111111111111111111".Reverse().ToArray()),
	new string("100000000000000000000000000001000000000000000000000000000000000000000000000000000000000111111111111111111111111111111111111111111111111111111111110000000000000000000000000000111111111111111111111111111100000000000000000000000000001111111111111111111111111111".Reverse().ToArray()),
	new string("111111111111111111111111111111000000000000000000000000000000000000000000000000000000000100000000000000000000000000001000000000000000000000000000000000000000000000000000000000111111111111111111111111111100000000000000000000000000001111111111111111111111111111".Reverse().ToArray()),
	new string("111111111111111111111111111111111111111111111111111111111111111111111111111111111111111100000000000000000000000000001111111111111111111111111111111111111111111111111111111111000000000000000000000000000000000000000000000000000000000000000000000000000000000000".Reverse().ToArray()),
	new string("111111111111111111111111111111000000000000000000000000000000000000000000000000000000000111111111111111111111111111111000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000001111111111111111111111111111".Reverse().ToArray()),
	new string("111111111111111111111111111111111111111111111111111111111111111111111111111111111111111100000000000000000000000000001000000000000000000000000000001111111111111111111111111111000000000000000000000000000011111111111111111111111111110000000000000000000000000000".Reverse().ToArray()),
	new string("111111111111111111111111111111111111111111111111111111111111111111111111111111111111111100000000000000000000000000001000000000000000000000000000000000000000000000000000000000000000000000000000000000000011111111111111111111111111110000000000000000000000000000".Reverse().ToArray())
	};

	var aStego = new AssocStego(etalons);
	aStego.CreateKey();

	const string pwd = "пароль-перестановки-носителей";

	// Для демонстрации создаётся тестовый BMP; замените на свой файл.
	string cover = Path.Combine(Path.GetTempPath(), "cover.bmp");
	string stego = Path.Combine(Path.GetTempPath(), "stego.bmp");
	if (!File.Exists(cover)) CreateTestBmp(cover, 256, 256);

	var probe = new BmpPixelCarrier(cover, pwd);
	new
	{
		Изображение = $"{probe.Width}x{probe.Height}",
		Носителей = probe.CarrierCount,
		ДлинаЭталона = aStego.etalonLength,
		НосителейНаБайт = 2 * aStego.etalonLength,
		ЁмкостьБайт = AssocStegoBmp.Capacity(probe, aStego)
	}.Dump("Контейнер");

	var message = Encoding.UTF8.GetBytes("Совещание в 14:30, аудитория 401");

	AssocStegoBmp.Embed(cover, stego, message, aStego, pwd);

	Encoding.UTF8.GetString(AssocStegoBmp.Extract(stego, aStego, pwd))
		.Dump("Извлечено");

	CompareFiles(cover, stego).Dump("Отличие стего от оригинала");
}

// -----------------------------------------------------------------------------
//  Вспомогательное: генерация тестового BMP и сверка результата
// -----------------------------------------------------------------------------
static void CreateTestBmp(string path, int width, int height)
{
	int stride = ((width * 24 + 31) / 32) * 4;
	int pixelBytes = stride * height;
	var f = new byte[54 + pixelBytes];

	f[0] = (byte)'B'; f[1] = (byte)'M';
	BitConverter.GetBytes(54 + pixelBytes).CopyTo(f, 2);
	BitConverter.GetBytes(54).CopyTo(f, 10);          // bfOffBits
	BitConverter.GetBytes(40).CopyTo(f, 14);          // biSize
	BitConverter.GetBytes(width).CopyTo(f, 18);
	BitConverter.GetBytes(height).CopyTo(f, 22);
	BitConverter.GetBytes((short)1).CopyTo(f, 26);    // biPlanes
	BitConverter.GetBytes((short)24).CopyTo(f, 28);   // biBitCount
	BitConverter.GetBytes(0).CopyTo(f, 30);           // BI_RGB
	BitConverter.GetBytes(pixelBytes).CopyTo(f, 34);

	var rnd = new Random(12345);
	for (int y = 0; y < height; y++)
		for (int x = 0; x < width; x++)
		{
			int o = 54 + y * stride + x * 3;
			f[o + 0] = (byte)Math.Clamp(x * 255 / width + rnd.Next(-8, 9), 0, 255);   // B
			f[o + 1] = (byte)Math.Clamp(y * 255 / height + rnd.Next(-8, 9), 0, 255);  // G
			f[o + 2] = (byte)Math.Clamp(128 + rnd.Next(-20, 21), 0, 255);             // R
		}

	File.WriteAllBytes(path, f);
}

static object CompareFiles(string a, string b)
{
	byte[] x = File.ReadAllBytes(a), y = File.ReadAllBytes(b);
	int diff = 0, maxDelta = 0;
	for (int i = 0; i < Math.Min(x.Length, y.Length); i++)
		if (x[i] != y[i]) { diff++; maxDelta = Math.Max(maxDelta, Math.Abs(x[i] - y[i])); }
	return new
	{
		РазмерСовпадает = x.Length == y.Length,
		ИзмененоБайт = diff,
		МаксимальныйСдвигЗначения = maxDelta
	};
}

// -----------------------------------------------------------------------------
//  Ключевая перестановка носителей без материализации массива.
//
//  Наивный Фишер–Йейтс на 1920x1080x3 потребовал бы int[6 220 800] = 25 МБ,
//  на 100-мегапиксельном снимке — свыше гигабайта. Вместо этого строится
//  псевдослучайная биекция множества {0..n-1} сетью Фейстеля на 2*halfBits битах
//  с блужданием по циклу (cycle-walking): память O(1), доступ O(1).
//  Сеть Фейстеля — биекция при любой раундовой функции, а cycle-walking
//  сохраняет биективность при сужении на {0..n-1}.
// -----------------------------------------------------------------------------
public sealed class IndexPermutation
{
	const int Rounds = 4;
	readonly int n, halfBits;
	readonly uint mask;
	readonly ulong[] roundKeys = new ulong[Rounds];

	public IndexPermutation(int n, string password, byte[] salt = null)
	{
		if (n <= 0) throw new ArgumentOutOfRangeException(nameof(n));
		this.n = n;

		int bits = 1;
		while ((1L << bits) < n) bits++;
		halfBits = (bits + 1) / 2;
		mask = halfBits == 32 ? uint.MaxValue : (1u << halfBits) - 1;

		salt ??= Encoding.UTF8.GetBytes("AssocStego/BMP/v1");
		using var kdf = new Rfc2898DeriveBytes(password, salt, 200_000, HashAlgorithmName.SHA256);
		byte[] material = kdf.GetBytes(8 * Rounds);
		for (int i = 0; i < Rounds; i++)
			roundKeys[i] = BitConverter.ToUInt64(material, i * 8);
	}

	uint F(uint x, ulong k)
	{
		ulong v = (x + 0x9E3779B97F4A7C15UL) ^ k;
		v *= 0xBF58476D1CE4E5B9UL; v ^= v >> 27;
		v *= 0x94D049BB133111EBUL; v ^= v >> 31;
		return (uint)v & mask;
	}

	/// <summary>Порядковый номер -> номер носителя. Биекция {0..n-1} -> {0..n-1}.</summary>
	public int Map(int i)
	{
		uint x = (uint)i;
		do
		{
			uint l = x & mask, r = (x >> halfBits) & mask;
			for (int round = 0; round < Rounds; round++)
			{
				uint nl = r;
				r = l ^ F(r, roundKeys[round]);
				l = nl;
			}
			x = (r << halfBits) | l;
		}
		while (x >= (uint)n);
		return (int)x;
	}
}

// -----------------------------------------------------------------------------
//  Режим внесения изменения в байт-носитель.
// -----------------------------------------------------------------------------
public enum CarrierMode
{
	/// <summary>Классическая замена LSB: v = (v &amp; ~1) | bit. Меняется ровно бит 0,
	/// значение остаётся внутри пары {2i, 2i+1}. Эта замкнутость пар и есть та
	/// структурная асимметрия, на которой построены RS-анализ и SPA.</summary>
	Replacement,

	/// <summary>LSB matching: v = v ± 1 со случайным знаком (на краях диапазона знак
	/// вынужденный). Младший бит инвертируется гарантированно, чтение идентично,
	/// значение по-прежнему меняется ровно на единицу, но перенос может уйти
	/// в старшие разряды и парная асимметрия не возникает.</summary>
	Matching
}

// -----------------------------------------------------------------------------
//  Доступ к BMP как к массиву бит-носителей.
//
//  Поддерживаются 24- и 32-битные несжатые BMP (BI_RGB, а для 32 bpp также
//  BI_BITFIELDS). Палитровые форматы (1/4/8 bpp) сознательно отвергаются:
//  правка младшего бита ИНДЕКСА переводит пиксель в соседнюю запись палитры,
//  цвет которой произволен, — искажение становится визуально заметным.
//
//  Носителями служат только байты каналов B, G, R реальных пикселей:
//    * байты выравнивания строки до 4 байт пропускаются — они константны,
//      многие редакторы их нормализуют, а ненулевое содержимое там подозрительно;
//    * альфа-канал 32 bpp пропускается — он обычно равен 255 по всему полю,
//      и любой шум в нём виден в гистограмме сразу.
// -----------------------------------------------------------------------------
public sealed class BmpPixelCarrier
{
	readonly byte[] data;
	readonly int offBits, width, height, bytesPerPixel, stride;
	readonly IndexPermutation perm;
	readonly CarrierMode mode;

	public int CarrierCount { get; }
	public int ChangedCount { get; private set; }
	public int Width => width;
	public int Height => height;

	public BmpPixelCarrier(string bmpPath, string password,
						   CarrierMode mode = CarrierMode.Matching)
		: this(File.ReadAllBytes(bmpPath), password, mode) { }

	public BmpPixelCarrier(byte[] fileBytes, string password,
						   CarrierMode mode = CarrierMode.Matching)
	{
		data = fileBytes;
		this.mode = mode;

		if (data.Length < 54 || data[0] != 'B' || data[1] != 'M')
			throw new InvalidDataException("Файл не является BMP.");

		offBits = BitConverter.ToInt32(data, 10);
		width = BitConverter.ToInt32(data, 18);
		int rawHeight = BitConverter.ToInt32(data, 22);
		int bitCount = BitConverter.ToUInt16(data, 28);
		int compression = BitConverter.ToInt32(data, 30);

		height = Math.Abs(rawHeight);   // rawHeight < 0 — строки сверху вниз; порядок
										// не важен: обе стороны идут в порядке файла

		if (bitCount != 24 && bitCount != 32)
			throw new NotSupportedException(
				$"Поддерживаются только 24 и 32 bpp, а в файле {bitCount} bpp. " +
				"Палитровые BMP для LSB непригодны.");
		if (compression != 0 && !(compression == 3 && bitCount == 32))
			throw new NotSupportedException("Поддерживаются только несжатые BMP (BI_RGB/BI_BITFIELDS).");
		if (width <= 0 || height <= 0)
			throw new InvalidDataException("Некорректные размеры изображения.");

		bytesPerPixel = bitCount / 8;
		stride = ((width * bitCount + 31) / 32) * 4;

		long needed = (long)offBits + (long)stride * height;
		if (needed > data.Length)
			throw new InvalidDataException("Файл усечён: массив пикселей короче объявленного.");

		CarrierCount = checked(width * height * 3);   // по три цветовых байта на пиксель
		perm = new IndexPermutation(CarrierCount, password);
	}

	int OffsetOf(int index)
	{
		int f = perm.Map(index);
		int pixel = f / 3, channel = f % 3;
		int row = pixel / width, col = pixel % width;
		return offBits + row * stride + col * bytesPerPixel + channel;
	}

	public int GetBit(int index) => data[OffsetOf(index)] & 1;

	public void SetBit(int index, int bit)
	{
		int off = OffsetOf(index);
		byte v = data[off];
		if ((v & 1) == (bit & 1)) return;

		if (mode == CarrierMode.Replacement)
		{
			data[off] = (byte)((v & 0xFE) | (bit & 1));
		}
		else
		{
			int delta = v == 0 ? 1
					  : v == 255 ? -1
					  : (RandomNumberGenerator.GetInt32(2) == 0 ? -1 : 1);
			data[off] = (byte)(v + delta);   // ±1 всегда инвертирует младший бит
		}
		ChangedCount++;
	}

	/// <summary>Заголовки, палитра и выравнивание не изменяются — записывается
	/// исходный буфер с правками в пиксельных байтах.</summary>
	public void Save(string outputPath) => File.WriteAllBytes(outputPath, data);

	public byte[] ToArray() => (byte[])data.Clone();
}

// -----------------------------------------------------------------------------
//  Связка AssocStego <-> BMP.
// -----------------------------------------------------------------------------
public static class AssocStegoBmp
{
	const int HeaderBytes = 4;   // длина полезной нагрузки, big-endian

	static void SetBufBit(byte[] buf, int bitIndex, bool value)
	{
		// Та же нумерация бит, что и в AssocStego.CreateVector
		int byteIndex = buf.Length - 1 - (bitIndex >> 3);
		byte m = (byte)(1 << (bitIndex & 7));
		if (value) buf[byteIndex] |= m; else buf[byteIndex] &= (byte)~m;
	}

	/// <summary>Максимальная длина сообщения в байтах для данного изображения.</summary>
	public static int Capacity(BmpPixelCarrier carrier, AssocStego stego)
		=> carrier.CarrierCount / (2 * stego.etalonLength) - HeaderBytes;

	public static void Embed(string inBmp, string outBmp, byte[] message,
							 AssocStego stego, string password,
							 CarrierMode mode = CarrierMode.Matching)
	{
		var carrier = new BmpPixelCarrier(inBmp, password, mode);
		int L = stego.etalonLength;

		var payload = new byte[HeaderBytes + message.Length];
		payload[0] = (byte)(message.Length >> 24);
		payload[1] = (byte)(message.Length >> 16);
		payload[2] = (byte)(message.Length >> 8);
		payload[3] = (byte)message.Length;
		Buffer.BlockCopy(message, 0, payload, HeaderBytes, message.Length);

		long need = (long)payload.Length * 2 * L;
		if (need > carrier.CarrierCount)
			throw new InvalidOperationException(
				$"Не хватает носителей: нужно {need}, доступно {carrier.CarrierCount}. " +
				$"Максимум для этого изображения — {Capacity(carrier, stego)} байт.");

		int pos = 0;
		var buf = new byte[(L + 7) >> 3];
		foreach (byte b in payload)
		{
			EmbedNibble(carrier, stego, (b >> 4) & 0x0F, ref pos, buf, L);
			EmbedNibble(carrier, stego, b & 0x0F, ref pos, buf, L);
		}

		carrier.Save(outBmp);

		Console.WriteLine(
			$"Встроено {message.Length} байт. Задействовано {pos} носителей из {carrier.CarrierCount}, " +
			$"изменено {carrier.ChangedCount} ({100.0 * carrier.ChangedCount / Math.Max(pos, 1):F2} % " +
			$"задействованных, {100.0 * carrier.ChangedCount / carrier.CarrierCount:F3} % изображения).");
	}

	static void EmbedNibble(BmpPixelCarrier carrier, AssocStego stego, int nibble,
							ref int pos, byte[] buf, int L)
	{
		// 1. Контейнер — собственная LSB-плоскость изображения.
		Array.Clear(buf, 0, buf.Length);
		for (int i = 0; i < L; i++)
			if (carrier.GetBit(pos + i) == 1) SetBufBit(buf, i, true);

		// 2. Ассоциативное встраивание: правятся только позиции маски.
		BitVector stegoVec = stego.HideEtalon(nibble, new BitVector(buf, L));

		// 3. Запись обратно; SetBit сам отбрасывает совпадающие биты.
		for (int i = 0; i < L; i++)
			carrier.SetBit(pos + i, stegoVec.GetBit(i) ? 1 : 0);

		pos += L;
	}

	public static byte[] Extract(string stegoBmp, AssocStego stego, string password)
	{
		var carrier = new BmpPixelCarrier(stegoBmp, password);
		int L = stego.etalonLength;
		int pos = 0;
		var buf = new byte[(L + 7) >> 3];

		long length = 0;
		for (int i = 0; i < HeaderBytes; i++)
			length = (length << 8) | (uint)ExtractByte(carrier, stego, ref pos, buf, L);

		long need = (HeaderBytes + length) * 2 * L;
		if (length < 0 || need > carrier.CarrierCount)
			throw new InvalidOperationException(
				"Заголовок содержит недостоверную длину — неверный пароль, ключ или изображение.");

		var result = new byte[length];
		for (int i = 0; i < length; i++)
			result[i] = (byte)ExtractByte(carrier, stego, ref pos, buf, L);
		return result;
	}

	static int ExtractByte(BmpPixelCarrier carrier, AssocStego stego,
						   ref int pos, byte[] buf, int L)
		=> (ExtractNibble(carrier, stego, ref pos, buf, L) << 4)
		 | ExtractNibble(carrier, stego, ref pos, buf, L);

	static int ExtractNibble(BmpPixelCarrier carrier, AssocStego stego,
							 ref int pos, byte[] buf, int L)
	{
		Array.Clear(buf, 0, buf.Length);
		for (int i = 0; i < L; i++)
			if (carrier.GetBit(pos + i) == 1) SetBufBit(buf, i, true);
		pos += L;

		int idx = stego.DiscloseEtalon(new BitVector(buf, L));
		if (idx < 0)
			throw new InvalidOperationException("Полубайт не распознан: неверный ключ или контейнер повреждён.");
		return idx;
	}
}

public class AssocStego
{
	public readonly BitVector[] etalons;
	public readonly int etalonLength;
	readonly BitVector zeroVector;
	List<int>[] maskUnitPositions;
	BitVector[] key;

	public IReadOnlyList<int>[] MaskUnitPositions => maskUnitPositions;

	public BitVector[] Key
	{
		get => key ?? throw new InvalidOperationException("Ключ ещё не сгенерирован и не задан.");
		set
		{
			if (value is null)
				throw new ArgumentNullException(nameof(value));

			if (value.Length != etalons.Length)
				throw new ArgumentException("Длина ключа должна совпадать с количеством эталонов.", nameof(value));

			key = value;
		}
	}

	public AssocStego(params string[] e)
	{
		if (e is null || e.Length == 0)
			throw new ArgumentException("Не передано ни одного эталона.", nameof(e));

		etalonLength = e[0].Length;
		if (e.Any(s => s is null || s.Length != etalonLength))
			throw new ArgumentException("Все эталоны должны иметь одинаковую длину.");

		etalons = new BitVector[e.Length];
		maskUnitPositions = new List<int>[e.Length];
		for (int i = 0; i < e.Length; i++)
			maskUnitPositions[i] = new List<int>();

		zeroVector = new BitVector((etalonLength + 7) & ~7); // Нулевой вектор, кратный 8 битам.

		for (int i = 0; i < e.Length; i++)
			etalons[i] = new BitVector(e[i]);
	}

	public BitVector[] CreateKey()
	{
		var eIndexes = Enumerable.Range(0, etalons.Length).ToList();
		CreateKey(eIndexes);
		var masks = new BitVector[etalons.Length];
		for (int i = 0; i < etalons.Length; i++)
			masks[i] = CreateVector(etalonLength, maskUnitPositions[i].ToArray());

		Key = masks;

		return masks;
	}

	public void CreateKey(List<int> eIndexes, bool firstStepPermutation = true, bool resetMaskUnitPositions = true)
	{
		if (resetMaskUnitPositions) ResetMaskUnitPositions();

		if (eIndexes is null) throw new ArgumentNullException(nameof(eIndexes));
		if (eIndexes.Count < 2) return;

		BitVector a_0 = new(etalonLength);
		BitVector a_1 = new(etalonLength);

		// Случайная перестановка исходного множества на начальном шаге.
		var c = firstStepPermutation ? CreateCryptoPermutation(eIndexes) : eIndexes;

		var d_1 = new List<int> { c[0] };

		a_0 = etalons[c[0]] ^ etalons[c[1]];

		// Формирование дихотомальных множеств.
		for (int i = 0; i < c.Count - 2; i++)
		{
			a_1 = etalons[c[0]] ^ etalons[c[i + 2]];
			var a_3 = a_0 & a_1;
			if (a_3 == zeroVector) d_1.Add(c[i + 2]);
			else a_0 = a_3;
		}

		// Выявляем позицию единичного элемента a_0 случайным образом.
		int randomOneBitIndex = GetRandomOneBitIndex(a_0);

		// Фиксируем позицию единичного бита инверсной матрицы масок 
		// для всех эталонов, задействованных в анализе.
		foreach (var idx in c)
			maskUnitPositions[idx].Add(randomOneBitIndex);

		// Формирование разности множеств (c - d).
		var d_2 = c.Except(d_1).ToList();

		// Параллельная обработка дихотомальных множеств рекурсивным образом.
		Parallel.Invoke(
			() => CreateKey(d_1, true, false),
			() => CreateKey(d_2, true, false)
		);

	}

	public void ValidateKeysOrThrow(BitVector[] key)
	{
		var map = new Dictionary<string, int>(StringComparer.Ordinal);

		for (int i = 0; i < etalons.Length; i++)
		{
			var sig = etalons[i] & key[i];
			string sigStr = sig.ToString(); // можно сериализовать в строку, ок
			if (map.TryGetValue(sigStr, out int j))
				throw new InvalidOperationException($"Неоднозначные ключи: эталоны {j} и {i} имеют одинаковую подпись по своим маскам.");
			map[sigStr] = i;
		}
	}


	public int DiscloseEtalon(BitVector stegoContainer)
	{
		for (int i = 0; i < etalons.Length; i++)
		{
			// Проверяем совпадение по маске
			if ((stegoContainer & key[i]) == (etalons[i] & key[i]))
				return i; // найден совпадающий эталон
		}
		return -1; // ничего не распознано
	}

	public BitVector HideEtalon(int eIndex)
	{
		BitVector container = GenerateContainer(etalonLength);
		return container ^ ((container ^ etalons[eIndex]) & key[eIndex]);
	}

	// ЕДИНСТВЕННОЕ ДОПОЛНЕНИЕ К ИСХОДНОМУ КЛАССУ.
	// Перегрузка с внешним контейнером: правятся только позиции маски,
	// остальные биты контейнера сохраняются. На ней держится встраивание в BMP.
	public BitVector HideEtalon(int eIndex, BitVector container)
		=> container ^ ((container ^ etalons[eIndex]) & key[eIndex]);

	public byte[] HideByte(byte value)
	{
		int hi = (value >> 4) & 0x0F; // старший полубайт (0..15)
		int lo = value & 0x0F;        // младший полубайт (0..15)

		BitVector hiContainer = HideEtalon(hi);
		BitVector loContainer = HideEtalon(lo);

		byte[] hiBytes = hiContainer.ToByteArray();
		byte[] loBytes = loContainer.ToByteArray();

		// объединяем два массива в один
		byte[] result = new byte[hiBytes.Length + loBytes.Length];
		Buffer.BlockCopy(hiBytes, 0, result, 0, hiBytes.Length);
		Buffer.BlockCopy(loBytes, 0, result, hiBytes.Length, loBytes.Length);

		return result;
	}

	public byte DiscloseByte(byte[] value)
	{
		if (value == null || value.Length == 0)
			throw new ArgumentException("Пустой входной массив", nameof(value));

		int containerByteLen = (etalonLength + 7) >> 3; // длина одного контейнера в байтах  
		if (value.Length != containerByteLen * 2)
			throw new ArgumentException("Неверная длина скрытого байта", nameof(value));

		// разделяем на две части
		byte[] hiBytes = new byte[containerByteLen];
		byte[] loBytes = new byte[containerByteLen];

		Buffer.BlockCopy(value, 0, hiBytes, 0, containerByteLen);
		Buffer.BlockCopy(value, containerByteLen, loBytes, 0, containerByteLen);

		// восстанавливаем BitVector
		BitVector hiContainer = new BitVector(hiBytes, etalonLength);
		BitVector loContainer = new BitVector(loBytes, etalonLength);

		// раскрываем полубайты
		int hi = DiscloseEtalon(hiContainer);
		int lo = DiscloseEtalon(loContainer);

		if (hi < 0 || lo < 0)
			throw new InvalidOperationException("Не удалось распознать скрытый байт — неверные контейнеры или ключ.");

		// собираем байт: hi = старшие 4 бита, lo = младшие 4
		return (byte)((hi << 4) | lo);
	}

	public BitVector GenerateContainer(int bitLength)
	{
		int byteCount = (bitLength + 7) >> 3;
		byte[] randomBytes = new byte[byteCount];
		RandomNumberGenerator.Fill(randomBytes);
		return new BitVector(randomBytes, bitLength);
	}

	int GetRandomOneBitIndex(BitVector v)
	{
		var ones = new List<int>();

		// Собираем индексы всех единичных битов
		for (int i = 0; i < v.BitLength; i++)
			if (v.GetBit(i)) ones.Add(i);

		// Выбираем случайный элемент из списка
		return ones[RandomNumberGenerator.GetInt32(ones.Count)];
	}

	List<int> CreateCryptoPermutation(List<int> list)
	{
		// Равномерная перестановка элементов алгоритмом Фишера–Йейтса с криптографическим выбором индекса
		for (int i = list.Count - 1; i > 0; i--)
		{
			int j = RandomNumberGenerator.GetInt32(i + 1);
			(list[i], list[j]) = (list[j], list[i]);
		}
		return list;
	}

	void ResetMaskUnitPositions()
	{
		foreach (var list in maskUnitPositions)
			list.Clear();
	}

	BitVector CreateVector(int bitLength, params int[] nonZeroIndexes)
	{
		int BufferLength = ((bitLength + 7) / 8);
		byte[] _bitBuffer = new byte[BufferLength];
		foreach (var bitIndex in nonZeroIndexes)
		{
			if (bitIndex >= bitLength)
				throw new ArgumentOutOfRangeException(nameof(nonZeroIndexes), "Индекс бита выходит за пределы диапазона.");

			var byteIndex = BufferLength - 1 - bitIndex / 8;
			var bitOffset = bitIndex % 8;

			var mask = (byte)(1 << bitOffset);

			_bitBuffer[byteIndex] = (byte)(_bitBuffer[byteIndex] & ~mask);
			_bitBuffer[byteIndex] |= mask;
		}
		return new BitVector(_bitBuffer, bitLength);
	}
}
