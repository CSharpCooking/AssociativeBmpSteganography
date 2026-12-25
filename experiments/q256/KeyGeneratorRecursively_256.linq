<Query Kind="Program">
  <NuGetReference>BitVector</NuGetReference>
  <Namespace>BitVectorLib</Namespace>
  <Namespace>System.Globalization</Namespace>
  <Namespace>System.IO.Compression</Namespace>
  <Namespace>System.Numerics</Namespace>
  <Namespace>System.Security.Cryptography</Namespace>
  <Namespace>System.Threading.Tasks</Namespace>
</Query>

// Эксперимент с генерацией ключей (наборов масок) для 256 эталонов.
// Результат сразу записывается в файл «Результаты экспериментов при Q256.xlsx»
// того же вида, что и файл результатов для Q = 16, но без таблицы countMaskUnits:
// для этих эталонов каждая маска содержит ровно 8 единиц, поэтому счётчики всегда одинаковы.
// Маски первых SavedKeys ключей сохраняются в папку «Маски Q256 <дата и время>», по одному файлу JSON на ключ.

// Число исходных случайных перестановок. Каждая даёт 256 циклических сдвигов,
// поэтому всего генерируется BasePermutations * 256 ключей.
const int BasePermutations = 1000;

// Для скольких ключей сохранить маски (0 - не сохранять, BasePermutations * 256 - для всех).
// Один файл занимает около 80 КБ.
const int SavedKeys = 10;

const int EtalonCount = 256;
const int EtalonLength = 255;

void Main()
{
	string folder = Path.GetDirectoryName(Util.CurrentQueryPath) ?? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
	string path = Path.Combine(folder, "Результаты экспериментов при Q256.xlsx");
	string masksFolder = Path.Combine(folder, $"Маски Q256 {DateTime.Now:yyyy-MM-dd HH-mm-ss}");
	if (SavedKeys > 0) Directory.CreateDirectory(masksFolder);

	string[] etalons = CreateEtalons();
	long[] frequencyMaskUnits = new long[EtalonLength];
	int countPermutations = 0;
	object sync = new object();

	// Перестановки обрабатываются параллельно: у каждого потока свой генератор ключей и свои счётчики.
	Parallel.For(0, BasePermutations,
		() => (k: new KeyGenerator(etalons), frequency: new long[EtalonLength]),
		(baseIndex, _, local) =>
		{
			// Номера идут сначала по исходным перестановкам, затем по сдвигам,
			// поэтому первые ключи получены из разных исходных перестановок.
			int keyNumber = baseIndex + 1;
			foreach (List<int> permutation in CreateCyclicShifts())
			{
				local.k.CreateKey(permutation, false);
				if (keyNumber <= SavedKeys)
					SaveMasks(Path.Combine(masksFolder, $"Ключ {keyNumber:D5}.json"), keyNumber, local.k.MaskUnitPositions);
				keyNumber += BasePermutations;

				for (int idx = 0; idx < local.k.MaskUnitPositions.Length; idx++)
				{
					var item = local.k.MaskUnitPositions[idx];
					foreach (var v in item)
						local.frequency[v]++;
				}
			}
			int done = Interlocked.Add(ref countPermutations, EtalonCount);
			Util.Progress = (int)(100L * done / (BasePermutations * EtalonCount));
			return local;
		},
		local =>
		{
			lock (sync)
			{
				for (int i = 0; i < EtalonLength; i++) frequencyMaskUnits[i] += local.frequency[i];
			}
		});

	double mo = (double)frequencyMaskUnits.Sum() / ((long)countPermutations * EtalonCount);

	countPermutations.Dump("Число перестановок");
	mo.Dump("Мат. ожидание");
	frequencyMaskUnits.Select((v, idx) => (v, idx)).Dump("frequencyMaskUnits");
	SaveResults(path, mo, frequencyMaskUnits).Dump("Файл результатов");
	if (SavedKeys > 0) masksFolder.Dump("Папка с масками");
}

// 256 эталонов по 255 бит (симплексный код). Бит p эталона v равен чётности числа единиц в v & (p + 1).
// Любые два эталона различаются ровно в 128 позициях.
static string[] CreateEtalons() =>
	Enumerable.Range(0, EtalonCount)
		.Select(v => new string(Enumerable.Range(1, EtalonLength)
			.Select(f => BitOperations.PopCount((uint)(v & f)) % 2 == 0 ? '0' : '1')
			.Reverse().ToArray()))
		.ToArray();

// Случайная перестановка и все её циклические сдвиги: каждый эталон ровно по одному разу
// оказывается в каждой позиции. Полный список алгоритма 2 содержит r * (2 * (r/2)! - 1) перестановок
// и для r = 256 не может быть перебран.
static IEnumerable<List<int>> CreateCyclicShifts()
{
	int[] p = Enumerable.Range(0, EtalonCount).ToArray();
	for (int i = p.Length - 1; i > 0; i--)
	{
		int j = RandomNumberGenerator.GetInt32(i + 1);
		(p[i], p[j]) = (p[j], p[i]);
	}

	for (int shift = 0; shift < p.Length; shift++)
		yield return p.Skip(shift).Concat(p.Take(shift)).ToList();
}

public class KeyGenerator
{
	public readonly BitVector[] etalons;
	public readonly int etalonLength;
	private readonly BitVector zeroVector;
	private List<int>[] maskUnitPositions;

	public IReadOnlyList<int>[] MaskUnitPositions => maskUnitPositions;

	public KeyGenerator(params string[] e)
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

		zeroVector = new BitVector((etalonLength + 7) / 8 * 8);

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
			else
				a_0 = a_3;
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
		CreateKey(d_1, true, false);
		CreateKey(d_2, true, false);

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
}

static BitVector CreateVector(int bitLength, params int[] nonZeroIndexes)
{
	int BufferLength = ((bitLength + 7) / 8);
	byte[] _bitBuffer = new byte[BufferLength];
	foreach (var bitIndex in nonZeroIndexes)
	{
		if (bitIndex >= bitLength)
			throw new ArgumentOutOfRangeException(nameof(nonZeroIndexes), "Bit index is out of range.");

		var byteIndex = BufferLength - 1 - (bitIndex >> 3);
		var bitOffset = bitIndex % 8;

		var mask = (byte)(1 << bitOffset);

		_bitBuffer[byteIndex] = (byte)(_bitBuffer[byteIndex] & ~mask);
		_bitBuffer[byteIndex] |= mask;
	}
	return new BitVector(_bitBuffer, bitLength);
}

// Сохраняет маски одного ключа в JSON, по строке на эталон.
// BitVector.ToString() дополняет строку нулями слева до целого числа байтов, поэтому лишний ноль отбрасывается.
// Positions - позиции единиц маски, считая с нуля от младшего (правого) бита; Mask - сама маска из 255 бит.
static void SaveMasks(string path, int keyNumber, IReadOnlyList<int>[] maskUnitPositions)
{
	var masks = maskUnitPositions.Select((positions, etalon) =>
		$"    {{ \"Etalon\": {etalon}, \"Positions\": [{string.Join(", ", positions.OrderBy(p => p))}], " +
		$"\"Mask\": \"{CreateVector(EtalonLength, positions.ToArray()).ToString()[^EtalonLength..]}\" }}");

	File.WriteAllText(path,
		$"{{\n  \"Key\": {keyNumber},\n  \"EtalonCount\": {EtalonCount},\n  \"EtalonLength\": {EtalonLength},\n" +
		$"  \"Masks\": [\n{string.Join(",\n", masks)}\n  ]\n}}\n");
}

// Запись результатов в xlsx средствами .NET, без Excel и дополнительных библиотек.
// Возвращает путь к созданному файлу.
static string SaveResults(string path, double mo, long[] frequencyMaskUnits)
{
	byte[] workbook = CreateWorkbook(mo, frequencyMaskUnits);
	try
	{
		File.WriteAllBytes(path, workbook);
	}
	catch (IOException)
	{
		// Прежний файл открыт в Excel: сохраняем рядом под другим именем, чтобы не потерять расчёт.
		path = Path.Combine(Path.GetDirectoryName(path)!,
			$"{Path.GetFileNameWithoutExtension(path)} {DateTime.Now:yyyy-MM-dd HH-mm-ss}.xlsx");
		File.WriteAllBytes(path, workbook);
	}
	return path;
}

static byte[] CreateWorkbook(double mo, long[] frequencyMaskUnits)
{
	const string Declaration = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n";
	const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
	const string Relations = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
	const string PackageRelations = "http://schemas.openxmlformats.org/package/2006/relationships";
	const string ContentType = "application/vnd.openxmlformats-officedocument";

	// Стили ячеек: 1 - обычный, 2 - жирный, 3 - заголовок столбца, 4 - число.
	var rows = new StringBuilder();
	int row = 0;
	string Text(string column, string value, int style) =>
		$"<c r=\"{column}{row}\" s=\"{style}\" t=\"inlineStr\"><is><t>{value}</t></is></c>";
	string Number(string column, IFormattable value, int style) =>
		$"<c r=\"{column}{row}\" s=\"{style}\"><v>{value.ToString(null, CultureInfo.InvariantCulture)}</v></c>";
	void AddRow(Func<string> cells)
	{
		row++;
		rows.Append($"<row r=\"{row}\">{cells()}</row>");
	}

	AddRow(() => Text("A", "Мат. ожидание", 2));
	AddRow(() => Number("A", mo, 1));
	AddRow(() => "");
	AddRow(() => Text("A", "frequencyMaskUnits", 2));
	AddRow(() => Text("A", "Число повторений", 3) + Text("B", "Позиция", 3));
	int first = row + 1;
	for (int i = 0; i < frequencyMaskUnits.Length; i++)
		AddRow(() => Number("A", frequencyMaskUnits[i], 4) + Number("B", i, 4));
	int last = row;

	using var stream = new MemoryStream();
	using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
	{
		void Add(string name, string xml)
		{
			using var writer = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false));
			writer.Write(Declaration + xml);
		}

		Add("[Content_Types].xml",
			"<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">" +
			"<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>" +
			"<Default Extension=\"xml\" ContentType=\"application/xml\"/>" +
			$"<Override PartName=\"/xl/workbook.xml\" ContentType=\"{ContentType}.spreadsheetml.sheet.main+xml\"/>" +
			$"<Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"{ContentType}.spreadsheetml.worksheet+xml\"/>" +
			$"<Override PartName=\"/xl/styles.xml\" ContentType=\"{ContentType}.spreadsheetml.styles+xml\"/>" +
			$"<Override PartName=\"/xl/drawings/drawing1.xml\" ContentType=\"{ContentType}.drawing+xml\"/>" +
			$"<Override PartName=\"/xl/charts/chart1.xml\" ContentType=\"{ContentType}.drawingml.chart+xml\"/>" +
			"</Types>");

		Add("_rels/.rels",
			$"<Relationships xmlns=\"{PackageRelations}\">" +
			$"<Relationship Id=\"rId1\" Type=\"{Relations}/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>");

		Add("xl/workbook.xml",
			$"<workbook xmlns=\"{Main}\" xmlns:r=\"{Relations}\">" +
			"<sheets><sheet name=\"Результаты\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>");

		Add("xl/_rels/workbook.xml.rels",
			$"<Relationships xmlns=\"{PackageRelations}\">" +
			$"<Relationship Id=\"rId1\" Type=\"{Relations}/worksheet\" Target=\"worksheets/sheet1.xml\"/>" +
			$"<Relationship Id=\"rId2\" Type=\"{Relations}/styles\" Target=\"styles.xml\"/></Relationships>");

		Add("xl/styles.xml",
			$"<styleSheet xmlns=\"{Main}\">" +
			"<fonts count=\"3\">" +
			"<font><sz val=\"11\"/><name val=\"Calibri\"/><family val=\"2\"/></font>" +
			"<font><sz val=\"10\"/><name val=\"Calibri\"/><family val=\"2\"/></font>" +
			"<font><b/><sz val=\"10\"/><name val=\"Calibri\"/><family val=\"2\"/></font></fonts>" +
			"<fills count=\"2\"><fill><patternFill patternType=\"none\"/></fill><fill><patternFill patternType=\"gray125\"/></fill></fills>" +
			"<borders count=\"1\"><border><left/><right/><top/><bottom/><diagonal/></border></borders>" +
			"<cellStyleXfs count=\"1\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\"/></cellStyleXfs>" +
			"<cellXfs count=\"5\">" +
			"<xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\"/>" +
			"<xf numFmtId=\"0\" fontId=\"1\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyFont=\"1\"/>" +
			"<xf numFmtId=\"0\" fontId=\"2\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyFont=\"1\"/>" +
			"<xf numFmtId=\"0\" fontId=\"2\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyFont=\"1\" applyAlignment=\"1\"><alignment horizontal=\"left\" vertical=\"top\" wrapText=\"1\"/></xf>" +
			"<xf numFmtId=\"0\" fontId=\"1\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyFont=\"1\"/></cellXfs>" +
			"<cellStyles count=\"1\"><cellStyle name=\"Обычный\" xfId=\"0\" builtinId=\"0\"/></cellStyles></styleSheet>");

		Add("xl/worksheets/sheet1.xml",
			$"<worksheet xmlns=\"{Main}\" xmlns:r=\"{Relations}\">" +
			"<cols><col min=\"1\" max=\"1\" width=\"12\" customWidth=\"1\"/><col min=\"2\" max=\"2\" width=\"8\" customWidth=\"1\"/></cols>" +
			$"<sheetData>{rows}</sheetData><drawing r:id=\"rId1\"/></worksheet>");

		Add("xl/worksheets/_rels/sheet1.xml.rels",
			$"<Relationships xmlns=\"{PackageRelations}\">" +
			$"<Relationship Id=\"rId1\" Type=\"{Relations}/drawing\" Target=\"../drawings/drawing1.xml\"/></Relationships>");

		Add("xl/drawings/drawing1.xml", CreateDrawing(Relations));

		Add("xl/drawings/_rels/drawing1.xml.rels",
			$"<Relationships xmlns=\"{PackageRelations}\">" +
			$"<Relationship Id=\"rId1\" Type=\"{Relations}/chart\" Target=\"../charts/chart1.xml\"/></Relationships>");

		Add("xl/charts/chart1.xml", CreateChart(frequencyMaskUnits, first, last));
	}
	return stream.ToArray();
}

static string CreateDrawing(string relations) =>
	"<xdr:wsDr xmlns:xdr=\"http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\">" +
	"<xdr:twoCellAnchor>" +
	"<xdr:from><xdr:col>4</xdr:col><xdr:colOff>236220</xdr:colOff><xdr:row>0</xdr:row><xdr:rowOff>99060</xdr:rowOff></xdr:from>" +
	"<xdr:to><xdr:col>18</xdr:col><xdr:colOff>198120</xdr:colOff><xdr:row>30</xdr:row><xdr:rowOff>167640</xdr:rowOff></xdr:to>" +
	"<xdr:graphicFrame macro=\"\"><xdr:nvGraphicFramePr><xdr:cNvPr id=\"2\" name=\"Диаграмма 1\"/><xdr:cNvGraphicFramePr/></xdr:nvGraphicFramePr>" +
	"<xdr:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/></xdr:xfrm>" +
	"<a:graphic><a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/chart\">" +
	$"<c:chart xmlns:c=\"http://schemas.openxmlformats.org/drawingml/2006/chart\" xmlns:r=\"{relations}\" r:id=\"rId1\"/>" +
	"</a:graphicData></a:graphic></xdr:graphicFrame><xdr:clientData/></xdr:twoCellAnchor></xdr:wsDr>";

// Гистограмма «Число повторений единиц в позициях сгенерированных масок».
static string CreateChart(long[] frequencyMaskUnits, int first, int last)
{
	string Title(string text, bool bold, bool vertical) =>
		$"<c:title><c:tx><c:rich><a:bodyPr{(vertical ? " rot=\"-5400000\" vert=\"horz\"" : "")}/><a:p>" +
		$"<a:pPr><a:defRPr sz=\"1200\" b=\"{(bold ? 1 : 0)}\"/></a:pPr>" +
		$"<a:r><a:rPr lang=\"ru-RU\" sz=\"1200\" b=\"{(bold ? 1 : 0)}\"/><a:t>{text}</a:t></a:r></a:p></c:rich></c:tx><c:overlay val=\"0\"/></c:title>";
	string Values(string column, IEnumerable<long> values) =>
		$"<c:numRef><c:f>Результаты!${column}${first}:${column}${last}</c:f><c:numCache><c:formatCode>General</c:formatCode>" +
		$"<c:ptCount val=\"{frequencyMaskUnits.Length}\"/>" +
		string.Concat(values.Select((v, i) => $"<c:pt idx=\"{i}\"><c:v>{v}</c:v></c:pt>")) + "</c:numCache></c:numRef>";
	const string Line = "<a:ln w=\"9525\"><a:solidFill><a:srgbClr val=\"D9D9D9\"/></a:solidFill></a:ln>";
	const string Labels = "<c:txPr><a:bodyPr/><a:p><a:pPr><a:defRPr sz=\"900\"/></a:pPr><a:endParaRPr lang=\"ru-RU\"/></a:p></c:txPr>";

	return
		"<c:chartSpace xmlns:c=\"http://schemas.openxmlformats.org/drawingml/2006/chart\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\">" +
		"<c:roundedCorners val=\"0\"/><c:chart>" +
		Title("Число повторений единиц в позициях сгенерированных масок", true, false) +
		"<c:autoTitleDeleted val=\"0\"/><c:plotArea><c:layout/>" +
		"<c:barChart><c:barDir val=\"col\"/><c:grouping val=\"clustered\"/><c:varyColors val=\"0\"/>" +
		"<c:ser><c:idx val=\"0\"/><c:order val=\"0\"/><c:spPr><a:solidFill><a:srgbClr val=\"595959\"/></a:solidFill></c:spPr><c:invertIfNegative val=\"0\"/>" +
		$"<c:cat>{Values("B", Enumerable.Range(0, frequencyMaskUnits.Length).Select(i => (long)i))}</c:cat>" +
		$"<c:val>{Values("A", frequencyMaskUnits)}</c:val></c:ser>" +
		"<c:gapWidth val=\"50\"/><c:axId val=\"1\"/><c:axId val=\"2\"/></c:barChart>" +
		"<c:catAx><c:axId val=\"1\"/><c:scaling><c:orientation val=\"minMax\"/></c:scaling><c:delete val=\"0\"/><c:axPos val=\"b\"/>" +
		Title("Позиция бита маски", false, false) +
		$"<c:numFmt formatCode=\"General\" sourceLinked=\"0\"/><c:majorTickMark val=\"none\"/><c:minorTickMark val=\"none\"/><c:tickLblPos val=\"nextTo\"/><c:spPr>{Line}</c:spPr>" +
		Labels + "<c:crossAx val=\"2\"/><c:crosses val=\"autoZero\"/><c:auto val=\"0\"/><c:lblAlgn val=\"ctr\"/><c:lblOffset val=\"100\"/><c:noMultiLvlLbl val=\"0\"/></c:catAx>" +
		"<c:valAx><c:axId val=\"2\"/><c:scaling><c:orientation val=\"minMax\"/><c:min val=\"0\"/></c:scaling><c:delete val=\"0\"/><c:axPos val=\"l\"/>" +
		$"<c:majorGridlines><c:spPr>{Line}</c:spPr></c:majorGridlines>" +
		Title("Число повторений", false, true) +
		"<c:numFmt formatCode=\"General\" sourceLinked=\"0\"/><c:majorTickMark val=\"none\"/><c:minorTickMark val=\"none\"/><c:tickLblPos val=\"nextTo\"/>" +
		Labels + "<c:crossAx val=\"1\"/><c:crosses val=\"autoZero\"/><c:crossBetween val=\"between\"/></c:valAx>" +
		"</c:plotArea><c:plotVisOnly val=\"1\"/><c:dispBlanksAs val=\"gap\"/></c:chart></c:chartSpace>";
}
