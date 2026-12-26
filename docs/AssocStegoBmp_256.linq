<Query Kind="Program">
  <NuGetReference>BitVector</NuGetReference>
  <Namespace>BitVectorLib</Namespace>
  <Namespace>System.Numerics</Namespace>
  <Namespace>System.Security.Cryptography</Namespace>
  <Namespace>System.Text.Json</Namespace>
  <Namespace>System.Threading.Tasks</Namespace>
</Query>

// =============================================================================
//  AssocStegoBmp_256.linq
//  Вариант AssocStegoBmp.linq для 256 эталонов по 255 бит: скрывает файл в BMP.
//
//  Принцип прежний. HideEtalon имеет вид  container ^ ((container ^ etalon) & mask)
//  и выставляет только позиции маски. Контейнером служит собственная плоскость
//  младших битов изображения, поэтому меняются лишь те из 8 позиций маски,
//  где текущий бит не совпал с эталоном.
//
//  Отличия от варианта для 16 эталонов:
//    * номер эталона равен байту сообщения, деления на полубайты нет;
//    * на байт уходит 255 носителей вместо 516, вместимость почти вдвое больше;
//    * меняется в среднем 4 бита на байт сообщения (1,57 % занятых носителей);
//    * маски сохраняются в файл ключа, поэтому данные можно извлечь в другом запуске.
//      Формат тот же, что у файлов масок из KeyGeneratorRecursively_256.linq.
//
//  Подробное описание и пример с картинками: AssocStegoBmp_256.md.
//
//  Что записывается в картинку, по порядку:
//    соль (16 байт) x 5 | длина и признак кода Рида–Соломона (4 байта) x 5 | сообщение
//  Каждый байт занимает 255 носителей. Носитель - один байт цвета (B, G или R), данные хранит его младший бит.
//
//  Порядок обхода носителей.
//    1. Для каждой картинки создаётся случайная соль (16 байт). Она записывается в 5 копиях
//       в места, которые определяет только хеш масок.
//    2. Порядок обхода остальных носителей вычисляется из масок, соли и пароля, если он задан.
//       Поэтому он разный для каждой картинки, даже при том же ключе и той же картинке.
//    3. В этом порядке идут длина сообщения (тоже 5 копий) и само сообщение.
//  Каждый байт соли и длины восстанавливается голосованием: ошибки в двух копиях из пяти не мешают.
//  Если большинства нет, значит, ключ или пароль неверен либо данных в картинке нет.
//
//  Само сообщение от искажений защищает только код Рида–Соломона (UseReedSolomon). Без него
//  повреждённый байт извлекается с ошибкой без предупреждения: при 256 эталонах
//  любой контейнер соответствует какому-нибудь байту.
// =============================================================================

// Файлы ищутся и создаются в папке скрипта.
const string CoverFile = "MonaLisa.bmp";           // исходная картинка, 24 или 32 бита на пиксель, без сжатия
const string SecretFile = "Секрет.txt";            // что скрыть: любой файл; если его нет, создаётся пример
const string StegoFile = "MonaLisa_stego.bmp";     // картинка со скрытыми данными
const string RestoredFile = "Извлечено.txt";       // извлечённый файл
const string KeyFile = "MonaLisa.key.json";        // маски; если файла нет, создаётся новый ключ

// Необязательные настройки.
const string Password = "";            // пароль в дополнение к файлу ключа; у отправителя и получателя должен совпадать
const bool UseReedSolomon = false;     // исправление ошибок в сообщении; получатель узнаёт о нём из картинки

const int EtalonCount = 256;
const int EtalonLength = 255;

void Main()
{
	Hide();     // отправитель: нужны CoverFile, SecretFile, KeyFile и Password, если он задан
	Reveal();   // получатель: нужны StegoFile, KeyFile и Password, если он задан
}

void Hide()
{
	if (!File.Exists(PathOf(SecretFile)))
		File.WriteAllText(PathOf(SecretFile), "Совещание в 14:30, аудитория 401");

	var aStego = new AssocStego(CreateEtalons());
	if (File.Exists(PathOf(KeyFile)))
		LoadKey(PathOf(KeyFile), aStego);
	else
		SaveKey(PathOf(KeyFile), aStego.CreateKey());

	byte[] message = File.ReadAllBytes(PathOf(SecretFile));
	var probe = AssocStegoBmp.Open(PathOf(CoverFile), aStego);
	new
	{
		Изображение = $"{probe.Width}x{probe.Height}",
		Носителей = probe.CarrierCount,
		НосителейНаБайт = aStego.etalonLength,
		ЁмкостьБайт = AssocStegoBmp.Capacity(probe, aStego, UseReedSolomon),
		СообщениеБайт = message.Length,
		Пароль = Password.Length > 0,
		РидСоломон = UseReedSolomon
	}.Dump("Контейнер");

	AssocStegoBmp.Embed(PathOf(CoverFile), PathOf(StegoFile), message, aStego, Password, UseReedSolomon);
	CompareFiles(PathOf(CoverFile), PathOf(StegoFile)).Dump("Отличие от оригинала");
}

void Reveal()
{
	var aStego = new AssocStego(CreateEtalons());
	LoadKey(PathOf(KeyFile), aStego);

	byte[] message = AssocStegoBmp.Extract(PathOf(StegoFile), aStego, Password);
	File.WriteAllBytes(PathOf(RestoredFile), message);
	PathOf(RestoredFile).Dump($"Извлечено байт: {message.Length}");
}

static string PathOf(string name) => Path.Combine(
	Path.GetDirectoryName(Util.CurrentQueryPath) ?? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), name);

// 256 эталонов по 255 бит (симплексный код). Бит p эталона v равен чётности числа единиц в v & (p + 1).
// Любые два эталона различаются ровно в 128 позициях.
static string[] CreateEtalons() =>
	Enumerable.Range(0, EtalonCount)
		.Select(v => new string(Enumerable.Range(1, EtalonLength)
			.Select(f => BitOperations.PopCount((uint)(v & f)) % 2 == 0 ? '0' : '1')
			.Reverse().ToArray()))
		.ToArray();

// -----------------------------------------------------------------------------
//  Файл ключа: маски 256 эталонов. Он секретный, получателю его передают отдельно от картинки.
// -----------------------------------------------------------------------------
static void SaveKey(string path, BitVector[] masks)
{
	// Positions - позиции единиц маски, считая с нуля от младшего (правого) бита; Mask - сама маска из 255 бит.
	var lines = masks.Select((mask, etalon) =>
		$"    {{ \"Etalon\": {etalon}, \"Positions\": [{string.Join(", ", Enumerable.Range(0, EtalonLength).Where(p => mask.GetBit(p)))}], " +
		$"\"Mask\": \"{mask.ToString()[^EtalonLength..]}\" }}");

	File.WriteAllText(path,
		$"{{\n  \"EtalonCount\": {EtalonCount},\n  \"EtalonLength\": {EtalonLength},\n" +
		$"  \"Masks\": [\n{string.Join(",\n", lines)}\n  ]\n}}\n");
}

static void LoadKey(string path, AssocStego aStego)
{
	using var json = JsonDocument.Parse(File.ReadAllText(path));
	string[] masks = json.RootElement.GetProperty("Masks").EnumerateArray()
		.OrderBy(item => item.GetProperty("Etalon").GetInt32())
		.Select(item => item.GetProperty("Mask").GetString())
		.ToArray();
	if (masks.Length != EtalonCount || masks.Any(mask => mask.Length != EtalonLength))
		throw new InvalidDataException($"В файле ключа должно быть {EtalonCount} масок по {EtalonLength} бит.");
	aStego.Key = masks.Select(mask => new BitVector(mask)).ToArray();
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
	readonly int serviceCount;
	readonly IndexPermutation keyOrder;
	IndexPermutation messageOrder;
	readonly CarrierMode mode;

	public int CarrierCount { get; }
	public int ChangedCount { get; private set; }
	public int Width => width;
	public int Height => height;

	/// <param name="keyHash">Хеш масок: определяет места первых serviceCount носителей.</param>
	/// <param name="serviceCount">Сколько первых носителей доступно до вызова SetMessageOrder.</param>
	public BmpPixelCarrier(byte[] fileBytes, string keyHash, int serviceCount,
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
		this.serviceCount = serviceCount;
		keyOrder = new IndexPermutation(CarrierCount, keyHash);
	}

	/// <summary>Задаёт порядок всех носителей после служебных. Служебные он не затрагивает.</summary>
	/// <remarks>Получатель не может вычислить этот порядок сразу: сначала ему нужна соль, а она сама лежит
	/// в картинке. Поэтому порядков два. Первый (keyOrder) зависит только от масок, по нему читается соль.
	/// Второй (messageOrder) зависит ещё от соли и пароля и переставляет оставшиеся номера между собой.
	/// Обе перестановки взаимно однозначны, поэтому сообщение не может лечь поверх соли.</remarks>
	public void SetMessageOrder(string secret, byte[] salt) =>
		messageOrder = new IndexPermutation(CarrierCount - serviceCount, secret, salt);

	int OffsetOf(int index)
	{
		// Номера до serviceCount (копии соли) идут прямо в порядок от масок,
		// остальные сначала переставляются порядком сообщения.
		if (index >= serviceCount)
			index = serviceCount + messageOrder.Map(index - serviceCount);
		int f = keyOrder.Map(index);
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
	const int Copies = 5;        // копий соли и длины
	const int SaltBytes = 16;
	const int HeaderBytes = 4;   // длина сообщения, big-endian; старший бит - признак кода Рида–Соломона
	const uint ReedSolomonFlag = 0x80000000;

	/// <summary>Открывает картинку; носители под соль определяются только масками.</summary>
	public static BmpPixelCarrier Open(string path, AssocStego stego, CarrierMode mode = CarrierMode.Matching)
	{
		int L = stego.etalonLength;
		var carrier = new BmpPixelCarrier(File.ReadAllBytes(path), KeyHash(stego), Copies * SaltBytes * L, mode);
		if (carrier.CarrierCount < Copies * (SaltBytes + HeaderBytes) * L)
			throw new InvalidOperationException("Изображение слишком мало: в нём не помещаются соль и длина сообщения.");
		return carrier;
	}

	/// <summary>Хеш всех масок. Маски секретны, поэтому посторонний не узнает по нему места соли.</summary>
	static string KeyHash(AssocStego stego) => Convert.ToHexString(SHA256.HashData(
		Encoding.ASCII.GetBytes(string.Join("|", stego.Key.Select(mask => mask.ToString()[^stego.etalonLength..])))));

	static void SetBufBit(byte[] buf, int bitIndex, bool value)
	{
		// Та же нумерация бит, что и в AssocStego.CreateVector
		int byteIndex = buf.Length - 1 - (bitIndex >> 3);
		byte m = (byte)(1 << (bitIndex & 7));
		if (value) buf[byteIndex] |= m; else buf[byteIndex] &= (byte)~m;
	}

	/// <summary>Сколько байтов помещается после соли и длины.</summary>
	static int PayloadCapacity(BmpPixelCarrier carrier, AssocStego stego)
		=> carrier.CarrierCount / stego.etalonLength - Copies * (SaltBytes + HeaderBytes);

	/// <summary>Максимальная длина сообщения в байтах для данного изображения.</summary>
	public static int Capacity(BmpPixelCarrier carrier, AssocStego stego, bool reedSolomon)
	{
		int capacity = PayloadCapacity(carrier, stego);
		return reedSolomon ? ReedSolomon.DataLength(capacity) : capacity;
	}

	public static void Embed(string inBmp, string outBmp, byte[] message, AssocStego stego,
							 string password, bool reedSolomon, CarrierMode mode = CarrierMode.Matching)
	{
		var carrier = Open(inBmp, stego, mode);
		int L = stego.etalonLength;

		int capacity = Capacity(carrier, stego, reedSolomon);
		if (message.Length > capacity)
			throw new InvalidOperationException(
				$"Сообщение не помещается: {message.Length} байт, максимум для этого изображения {capacity} байт.");

		int pos = 0;
		var buf = new byte[(L + 7) >> 3];
		void Write(byte[] bytes)
		{
			foreach (byte b in bytes)
				EmbedByte(carrier, stego, b, ref pos, buf, L);
		}

		// 1. Соль. Она новая при каждом вызове, поэтому порядок обхода не повторяется,
		//    даже если скрывать тот же файл в той же картинке с тем же ключом.
		//    Копии идут подряд по номерам носителей, но перестановка разбрасывает их по всей картинке.
		byte[] salt = RandomNumberGenerator.GetBytes(SaltBytes);
		for (int i = 0; i < Copies; i++) Write(salt);

		// 2. С этого места порядок зависит от масок, соли и пароля. Пустой пароль ничего не меняет в схеме.
		carrier.SetMessageOrder(KeyHash(stego) + password, salt);

		// 3. Длина. Сообщение короче 2 ГБ, поэтому старший бит длины свободен:
		//    в нём получатель узнаёт, что сообщение закодировано кодом Рида–Соломона.
		uint value = (uint)message.Length | (reedSolomon ? ReedSolomonFlag : 0);
		byte[] header = { (byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value };
		for (int i = 0; i < Copies; i++) Write(header);

		// 4. Само сообщение.
		Write(reedSolomon ? ReedSolomon.Encode(message) : message);

		carrier.Save(outBmp);

		Console.WriteLine(
			$"Встроено {message.Length} байт. Задействовано {pos} носителей из {carrier.CarrierCount}, " +
			$"изменено {carrier.ChangedCount} ({100.0 * carrier.ChangedCount / pos:F2} % " +
			$"задействованных, {100.0 * carrier.ChangedCount / carrier.CarrierCount:F3} % изображения).");
	}

	static void EmbedByte(BmpPixelCarrier carrier, AssocStego stego, byte value,
						  ref int pos, byte[] buf, int L)
	{
		// 1. Контейнер — собственная LSB-плоскость изображения.
		Array.Clear(buf, 0, buf.Length);
		for (int i = 0; i < L; i++)
			if (carrier.GetBit(pos + i) == 1) SetBufBit(buf, i, true);

		// 2. Ассоциативное встраивание: правятся только позиции маски.
		BitVector stegoVec = stego.HideEtalon(value, new BitVector(buf, L));

		// 3. Запись обратно; SetBit сам отбрасывает совпадающие биты.
		for (int i = 0; i < L; i++)
			carrier.SetBit(pos + i, stegoVec.GetBit(i) ? 1 : 0);

		pos += L;
	}

	public static byte[] Extract(string stegoBmp, AssocStego stego, string password)
	{
		var carrier = Open(stegoBmp, stego);
		int L = stego.etalonLength;
		int pos = 0;
		var buf = new byte[(L + 7) >> 3];
		byte[] Read(int count)
		{
			var bytes = new byte[count];
			for (int i = 0; i < count; i++)
				bytes[i] = (byte)ExtractByte(carrier, stego, ref pos, buf, L);
			return bytes;
		}

		// 1. Соль: читается по порядку, который определяют только маски.
		//    С чужим ключом копии не совпадут между собой, и голосование не даст большинства.
		byte[] salt = Vote(Read(Copies * SaltBytes))
			?? throw new InvalidOperationException("Соль не найдена: неверный ключ, картинка сильно повреждена или в ней нет данных.");

		// 2. Соль и пароль дают порядок остальных носителей.
		carrier.SetMessageOrder(KeyHash(stego) + password, salt);

		// 3. Длина. Если пароль неверен, порядок другой, и копии длины тоже не совпадут.
		byte[] header = Vote(Read(Copies * HeaderBytes))
			?? throw new InvalidOperationException("Длина сообщения не найдена: неверный пароль или картинка сильно повреждена.");
		uint value = (uint)(header[0] << 24 | header[1] << 16 | header[2] << 8 | header[3]);
		bool reedSolomon = (value & ReedSolomonFlag) != 0;
		uint length = value & ~ReedSolomonFlag;
		if (length > Capacity(carrier, stego, reedSolomon))
			throw new InvalidOperationException("Недостоверная длина сообщения: неверный пароль или картинка сильно повреждена.");

		// 4. Сообщение.
		if (!reedSolomon)
			return Read((int)length);

		byte[] message = ReedSolomon.Decode(Read(ReedSolomon.EncodedLength((int)length)), out int corrected, out int failedBlocks);
		Console.WriteLine($"Код Рида–Соломона: исправлено байт {corrected}, неисправимых блоков {failedBlocks}.");
		return message;
	}

	/// <summary>Восстанавливает данные по копиям, записанным подряд: для каждого байта берётся
	/// значение, которое совпало в большинстве копий (не менее 3 из 5). Если большинства нет, возвращает null.</summary>
	/// <remarks>Байты голосуют независимо, поэтому в каждой копии могут быть испорчены разные байты.
	/// Случайное совпадение трёх копий из пяти для одного байта имеет вероятность около 1 к 6500,
	/// а для всех 16 байтов соли практически невозможно: так обнаруживаются неверный ключ и пароль.</remarks>
	static byte[] Vote(byte[] copies)
	{
		int length = copies.Length / Copies;
		var result = new byte[length];
		for (int i = 0; i < length; i++)
		{
			var winner = Enumerable.Range(0, Copies).GroupBy(c => copies[c * length + i]).MaxBy(g => g.Count());
			if (winner.Count() <= Copies / 2) return null;
			result[i] = winner.Key;
		}
		return result;
	}

	static int ExtractByte(BmpPixelCarrier carrier, AssocStego stego,
						   ref int pos, byte[] buf, int L)
	{
		Array.Clear(buf, 0, buf.Length);
		for (int i = 0; i < L; i++)
			if (carrier.GetBit(pos + i) == 1) SetBufBit(buf, i, true);
		pos += L;

		int idx = stego.DiscloseEtalon(new BitVector(buf, L));
		if (idx < 0)
			throw new InvalidOperationException("Байт не распознан: неверный ключ или контейнер повреждён.");
		return idx;
	}
}

// -----------------------------------------------------------------------------
//  Код Рида–Соломона RS(255, 223) над GF(256), многочлен поля 0x11D, корни a^0..a^31.
//  К каждым 223 байтам (в последнем блоке их может быть меньше) добавляются 32 проверочных;
//  в каждом блоке исправляется до 16 испорченных байтов, где бы они ни стояли.
//  Соседние байты блока лежат в далёких местах картинки, поэтому пятно повреждений
//  распределяется между блоками.
// -----------------------------------------------------------------------------
public static class ReedSolomon
{
	const int DataBytes = 223, ParityBytes = 32, BlockBytes = DataBytes + ParityBytes;

	static readonly byte[] exp = new byte[510];
	static readonly int[] log = new int[256];
	static readonly byte[] generator;   // коэффициенты от старшей степени, старший равен 1

	static ReedSolomon()
	{
		for (int i = 0, x = 1; i < 255; i++)
		{
			exp[i] = exp[i + 255] = (byte)x;
			log[x] = i;
			x <<= 1;
			if (x > 255) x ^= 0x11D;
		}

		generator = new byte[] { 1 };
		for (int i = 0; i < ParityBytes; i++)
		{
			var next = new byte[generator.Length + 1];
			for (int j = 0; j < generator.Length; j++)
			{
				next[j] ^= generator[j];
				next[j + 1] ^= Mul(generator[j], exp[i]);
			}
			generator = next;
		}
	}

	static byte Mul(byte a, byte b) => a == 0 || b == 0 ? (byte)0 : exp[log[a] + log[b]];
	static byte Div(byte a, byte b) => a == 0 ? (byte)0 : exp[log[a] + 255 - log[b]];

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
					parity[i] = (byte)((i + 1 < ParityBytes ? parity[i + 1] : 0) ^ Mul(generator[i + 1], factor));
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
	static int CorrectBlock(byte[] block)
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
			byte inverse = exp[(255 - power) % 255];
			if (Evaluate(locator, inverse) != 0) continue;

			byte derivative = 0;
			for (int i = 1; i <= count; i += 2)
				derivative ^= Mul(locator[i], Power(inverse, i - 1));
			if (derivative == 0) return -1;
			byte value = Mul(exp[power], Div(Evaluate(evaluator, inverse), derivative));
			corrections.Add((block.Length - 1 - power, value));
		}
		if (corrections.Count != count) return -1;

		foreach (var (index, value) in corrections) block[index] ^= value;
		return count;
	}

	static byte[] Syndromes(byte[] block)
	{
		var syndromes = new byte[ParityBytes];
		for (int i = 0; i < ParityBytes; i++)
			foreach (byte b in block)
				syndromes[i] = (byte)(Mul(syndromes[i], exp[i]) ^ b);
		return syndromes;
	}

	static byte Power(byte x, int n) => exp[log[x] * n % 255];

	static byte Evaluate(byte[] polynomial, byte x)
	{
		byte result = 0;
		for (int i = polynomial.Length - 1; i >= 0; i--)
			result = (byte)(Mul(result, x) ^ polynomial[i]);
		return result;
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
