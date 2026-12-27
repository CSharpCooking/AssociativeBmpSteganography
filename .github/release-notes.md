Консольная программа скрывает файл в картинке BMP и извлекает его обратно.

**[Описание работы с программой](https://github.com/CSharpCooking/AssociativeBmpSteganography/blob/main/docs/ConsoleProgram.md)** (есть и в архивах, файл `ConsoleProgram.md`)

| Файл | Кому подходит |
|---|---|
| `AssociativeBmpSteganography.exe` | Windows 10 и 11, 64 бита. Одна программа без распаковки, устанавливать .NET не нужно |
| `AssociativeBmpSteganography-win-x64.zip` | Та же программа с описанием и картинкой `MonaLisa.bmp` для пробы |
| `AssociativeBmpSteganography-portable.zip` | Windows, Linux, macOS с установленным .NET 8 Runtime |

Быстрый старт в терминале, открытом в папке с программой (двойной щелчок не подойдёт):

```powershell
.\AssociativeBmpSteganography.exe keygen --key my.key.json --etalons 256
.\AssociativeBmpSteganography.exe embed --key my.key.json --in MonaLisa.bmp --data secret.txt --out stego.bmp
.\AssociativeBmpSteganography.exe extract --key my.key.json --in stego.bmp --out restored.txt
```

Возможности:

* 16 или 256 эталонов, порядок обхода носителей свой у каждой картинки (случайная соль в 5 копиях);
* проверка целостности HMAC-SHA256;
* по желанию: гамма AES-256-CTR (`--gamma on`), код Рида–Соломона (`--reed-solomon on`), пароль на файл ключа.

**Изменение по сравнению с 1.0.0:** гамма теперь выключена по умолчанию, раньше сообщение шифровалось всегда.
Если шифрование нужно, добавляйте `--gamma on`. Картинки и ключи версии 1.0.0 читаются, но сама версия 1.0.0
не прочитает картинки, созданные без гаммы.

Программа не подписана, поэтому Windows может показать предупреждение SmartScreen. Стегоанализ не проводился.
