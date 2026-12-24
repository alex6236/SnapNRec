# SnapNRec

Скриншотер для Windows: снимки области экрана с аннотациями, история, запись видео со звуком (система + микрофон), офлайн-распознавание текста (OCR), печать и проверка звука. Работает без облака.

## Сборка

Нужен .NET 8 SDK.

```
dotnet build -c Release
```

Готовый exe: `bin\Release\net8.0-windows10.0.19041.0\Skrinshoter.exe`.

## Запись видео

Запись идёт в MP4 (H.264 + AAC) через Windows Media Foundation — кодировщик встроен в Windows 10/11, отдельные программы вроде ffmpeg не нужны. В Windows N может понадобиться пакет Media Feature Pack из Центра обновления Windows.
