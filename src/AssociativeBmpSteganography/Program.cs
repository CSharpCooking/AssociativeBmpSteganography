using System.Text;
using AssociativeBmp;
using AssociativeProtection;

const string PasswordEnv = "ASSOCIATIVE_KEY_PASSWORD";

Console.OutputEncoding = Encoding.UTF8;

try
{
    return Run(args);
}
catch (Exception ex) when (ex is ArgumentException or IOException or InvalidDataException or InvalidOperationException
                               or OverflowException or UnauthorizedAccessException
                               or System.Security.Cryptography.CryptographicException or System.Text.Json.JsonException)
{
    Console.Error.WriteLine($"Ошибка: {ex.Message}");
    return 1;
}

static int Run(string[] args)
{
    if (args.Length == 0)
        return Usage();

    var options = ParseOptions(args[1..]);
    string Option(string name) =>
        options.TryGetValue(name, out var value) ? value : throw new ArgumentException($"Не задан параметр --{name}.");
    bool Switch(string name) => options.GetValueOrDefault(name, "off") switch
    {
        "on" => true,
        "off" => false,
        var other => throw new ArgumentException($"Параметр --{name}: on или off, а не {other}."),
    };

    // Пароль берётся только из переменной окружения: параметры видны в списке процессов.
    var password = Environment.GetEnvironmentVariable(PasswordEnv);

    switch (args[0].ToLowerInvariant())
    {
        case "keygen":
        {
            var path = Option("key");
            if (File.Exists(path))
                throw new ArgumentException($"Файл уже существует: {path}. Без старого ключа скрытые данные не раскрыть.");
            var alphabet = options.GetValueOrDefault("etalons", "16") switch
            {
                "16" => AssociativeCodec.Hex16,
                "256" => AssociativeCodec.Byte256,
                var other => throw new ArgumentException($"Число эталонов: 16 или 256, а не {other}."),
            };
            ProtectionKeyFile.FromKey(ProtectionKey.Create(alphabet), password).Save(path);
            Console.WriteLine(string.IsNullOrEmpty(password)
                ? $"Ключ сохранён без пароля: {path}. Чтобы зашифровать его, задайте {PasswordEnv}."
                : $"Ключ сохранён и зашифрован паролем: {path}");
            return 0;
        }
        case "info":
        {
            var image = new BmpPixelCarrier(File.ReadAllBytes(Option("in")), "");
            Console.WriteLine($"{image.Width}x{image.Height}. Носителей: {image.CarrierCount}. " +
                              "Вместимость (имя и данные после сжатия):");
            foreach (var alphabet in new[] { AssociativeCodec.Hex16, AssociativeCodec.Byte256 })
            {
                var codec = AssociativeCodec.ForAlphabet(alphabet);
                Console.WriteLine($"  {codec.EtalonCount} эталонов: {BmpFileProtector.Capacity(image.CarrierCount, codec)} байт, " +
                                  $"с кодом Рида–Соломона {BmpFileProtector.Capacity(image.CarrierCount, codec, reedSolomon: true)} байт");
            }
            return 0;
        }
        case "embed":
        {
            var key = ProtectionKeyFile.LoadKey(Option("key"), password);
            var data = Option("data");
            var output = Option("out");
            var mode = options.GetValueOrDefault("mode", "matching") switch
            {
                "matching" => CarrierMode.Matching,
                "replacement" => CarrierMode.Replacement,
                var other => throw new ArgumentException($"Неизвестный режим: {other}."),
            };
            var result = BmpFileProtector.Embed(File.ReadAllBytes(Option("in")),
                new HiddenFile(Path.GetFileName(data), File.ReadAllBytes(data)), key, mode,
                reedSolomon: Switch("reed-solomon"), gamma: Switch("gamma"));
            File.WriteAllBytes(output, result.Bmp);
            Console.WriteLine($"Файл {data} скрыт в изображении {output}. Изменено {result.ChangedCount} байт цвета из " +
                              $"{result.CarrierCount} ({100.0 * result.ChangedCount / result.CarrierCount:F3} %).");
            return 0;
        }
        case "extract":
        {
            var key = ProtectionKeyFile.LoadKey(Option("key"), password);
            var hidden = BmpFileProtector.Extract(File.ReadAllBytes(Option("in")), key);
            var output = Option("out");
            File.WriteAllBytes(output, hidden.Data);
            Console.WriteLine($"Раскрыто {hidden.Data.Length} байт (исходное имя: {hidden.Name}). Результат: {output}");
            return 0;
        }
        default:
            return Usage();
    }
}

static Dictionary<string, string> ParseOptions(string[] args)
{
    var options = new Dictionary<string, string>();
    for (int i = 0; i < args.Length; i += 2)
    {
        if (!args[i].StartsWith("--") || i + 1 == args.Length)
            throw new ArgumentException($"Неверный параметр: {args[i]}.");
        options[args[i][2..]] = args[i + 1];
    }
    return options;
}

static int Usage()
{
    Console.WriteLine("""
        Ассоциативная стеганография: скрытие файлов в BMP

          keygen  --key secret.key.json [--etalons 16|256]
          info    --in cover.bmp
          embed   --key secret.key.json --in cover.bmp --data secret.txt --out stego.bmp
                  [--mode matching|replacement] [--gamma on|off] [--reed-solomon on|off]
          extract --key secret.key.json --in stego.bmp --out restored.txt

        Пароль файла ключа (необязательно): переменная ASSOCIATIVE_KEY_PASSWORD.
        """);
    return 2;
}
