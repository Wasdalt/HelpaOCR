<div align="center">

<img src="HelpaOCR/Assets/helpaocr.png" width="96" alt="HelpaOCR" />

# HelpaOCR

**Кроссплатформенное настольное приложение для быстрого захвата фрагментов экрана и локального распознавания текста (OCR).**

[![.NET 8](https://img.shields.io/badge/.NET-8.0-512BD4?style=flat-square&logo=dotnet)](https://dotnet.microsoft.com/download/dotnet/8.0)
[![Avalonia UI](https://img.shields.io/badge/Avalonia%20UI-11.0.10-8B44AC?style=flat-square)](https://avaloniaui.net/)
[![Python](https://img.shields.io/badge/Python-3.10%2B-3776AB?style=flat-square&logo=python&logoColor=white)](https://www.python.org/)
[![Tesseract OCR](https://img.shields.io/badge/OCR-Tesseract-008080?style=flat-square)](https://github.com/tesseract-ocr/tesseract)
[![Platforms](https://img.shields.io/badge/OS-Linux%20%7C%20Windows%20%7C%20macOS-333333?style=flat-square)](#поддержка-платформ)

</div>

---

## Скриншоты

| Распознавание текста (OCR) | Выделение области и предпросмотр | Настройки |
| :---: | :---: | :---: |
| ![Распознавание текста](docs/images/ocr-result.png) | ![Выделение области и предпросмотр](docs/images/crop-preview.jpg) | ![Настройки](docs/images/settings.png) |

---

## Возможности

- **Три способа получить изображение:**
  - **Снимок экрана** — полноэкранный оверлей с затемнением и выделением области рамкой (поддержка нескольких мониторов и HiDPI-масштабирования). На **Linux Wayland** при выборе фрагмента в портале GNOME (`< 85%` экрана) сразу переходит к распознаванию без лишнего шага.
  - **Из буфера обмена** — быстрое распознавание картинки, уже скопированной в буфер (удобно в связке с системным `PrintScreen`).
  - **Из файла** — загрузка готовых изображений (`.png`, `.jpg`, `.jpeg`, `.bmp`, `.webp`, `.tiff`).
- **Локальная предобработка и OCR без облаков:**
  - Автоматический композитинг альфа-канала на белый фон и перевод в оттенки серого.
  - Автоинверсия тёмных фрагментов (определяется по медиане яркости краёв изображения).
  - Увеличение `×2` (`INTER_LANCZOS4`) и бесшовные отступы по медиане фона перед передачей в **Tesseract OCR** (`--oem 1 --psm 6 --dpi 300`).
  - Поддержка языков `eng`, `rus` и `eng+rus`.
- **Работа с результатом:**
  - Просмотр, редактирование и повторное распознавание текста.
  - Копирование текста в буфер обмена в один клик или сохранение в `.txt`.
  - Просмотр и сохранение вырезанного изображения.
- **Системный трей (`TrayIcon`):** иконка в панели состояния Linux (AppIndicator), Windows и macOS с быстрым доступом к снимку экрана, буферу обмена, настройкам и сворачиванием окна при закрытии.
- **Быстрый запуск:** флаг `--capture` открывает захват экрана напрямую, минуя стартовое меню.

---

## Поддержка платформ

Интерфейс построен на **Avalonia UI 11 (MVVM)**, а захват экрана и активация окружения Python вынесены за платформенные интерфейсы (`IPlatform`, `IScreenshotService<double>`, `IVirtualEnvActivator`):

| Платформа | Захват экрана | Python `.venv` | Особенности |
| :--- | :--- | :--- | :--- |
| **Linux (Wayland)** | `xdg-desktop-portal` (`org.freedesktop.portal.Screenshot`) | `.venv/bin/python3` | Диалог портала GNOME/Wayland; фрагменты `< 85%` экрана сразу идут в OCR |
| **Linux (X11)** | `scrot -o` | `.venv/bin/python3` | Снимок без диалога, оверлей выделения для каждого монитора |
| **Windows** | `System.Drawing.Common` (`CopyFromScreen`) | `.venv\Scripts\python.exe` | Общий снимок всех мониторов и полноэкранный оверлей выделения |
| **macOS** | `/usr/sbin/screencapture -x -t png` | `.venv/bin/python3` | При первом запуске требуется разрешение **Screen Recording** |

---

## Стек и структура проекта

- **UI / Desktop:** C# `.NET 8.0`, `Avalonia` (`11.0.10`), `Avalonia.ReactiveUI`, `SixLabors.ImageSharp` (`3.1.4`)
- **OCR-пайплайн:** Python 3, `OpenCV`, `NumPy`, `pytesseract`, `Pillow`, `Tesseract OCR`

```text
HelpaOCR/
├── README.md
├── HelpaOCR.sln
├── docs/
│   └── images/                         # Скриншоты для README
└── HelpaOCR/
    ├── App.axaml(.cs)                  # Точка входа, Mutex, режим меню / --capture, AppConfig
    ├── Assets/
    │   ├── helpaocr.png                # Иконка приложения и ярлыка (Linux)
    │   └── helpaocr.ico                # Иконка окон и exe (Windows / Avalonia)
    ├── Models/
    │   ├── GnomeKeybindingManager.cs   # Авторегистрация хоткея в GNOME (gsettings)
    │   ├── ImageCropper.cs             # Состояние изображения и распознанного текста
    │   ├── ProjectPathProvider.cs      # Пути к Assets, ScriptPy, .venv и appconfig.json
    │   ├── Screen/ScreenManager.cs     # Информация о мониторах и масштабе
    │   └── SelectionToolCropping/      # Обработка выделения (HiDPI) и временные файлы
    ├── ViewModels/
    │   ├── MainWindowViewModel.cs      # Модель оверлея выделения
    │   └── Page/
    │       ├── SecondWindowViewModel.cs# Вкладки OCR / Изображение / Настройки, экспорт
    │       ├── PythonScriptExecutor.cs # Безопасный запуск OCR-скрипта (ArgumentList)
    │       └── *VirtualEnvActivator.cs # Выбор интерпретатора для Linux / Windows / macOS
    ├── Views/
    │   ├── LauncherWindow.axaml(.cs)   # Стартовое окно-меню
    │   ├── MainWindow.axaml(.cs)       # Полноэкранный оверлей выделения
    │   ├── SecondWindow.axaml(.cs)     # Окно результата, изображения и настроек
    │   ├── IPlatform.cs                # Платформенная фабрика и создание окон
    │   ├── IScreenshotService.cs       # Захват экрана (Windows / Wayland / X11 / macOS)
    │   └── ScreenshotCropper.cs        # Обрезка изображений через SixLabors.ImageSharp
    └── ScriptPy/
        ├── main.py                     # Предобработка (OpenCV/NumPy) и вызов Tesseract
        └── requirements.txt            # pillow, pytesseract, opencv-python, numpy
```

---

## Установка и запуск

### Предварительные требования
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- **Python 3.10+**
- **Tesseract OCR** с языковыми пакетами `eng` и `rus`

<details>
<summary><b>Linux (Wayland / X11)</b></summary>

1. **Установите системные пакеты:**
   - **Arch Linux / Manjaro:**
     ```bash
     sudo pacman -S tesseract tesseract-data-eng tesseract-data-rus python python-dbus python-gobject
     # Дополнительно для X11:
     sudo pacman -S scrot
     ```
   - **Ubuntu / Debian:**
     ```bash
     sudo apt update
     sudo apt install tesseract-ocr tesseract-ocr-rus python3-venv python3-dbus python3-gi
     # Дополнительно для X11:
     sudo apt install scrot
     ```
   - **Fedora:**
     ```bash
     sudo dnf install tesseract tesseract-langpack-rus python3 python3-dbus python3-gobject
     # Дополнительно для X11:
     sudo dnf install scrot
     ```

2. **Соберите проект и настройте Python-окружение:**
   ```bash
   dotnet build HelpaOCR.sln
   cd HelpaOCR/bin/Debug/net8.0/ScriptPy
   python3 -m venv .venv
   .venv/bin/pip install -r requirements.txt
   ```

3. **Запуск:**
   ```bash
   # Стартовое меню
   ./HelpaOCR/bin/Debug/net8.0/HelpaOCR

   # Мгновенный захват (удобно повесить на горячую клавишу)
   ./HelpaOCR/bin/Debug/net8.0/HelpaOCR --capture
   ```

</details>

<details>
<summary><b>Windows</b></summary>

1. Установите [Tesseract OCR for Windows (UB Mannheim)](https://github.com/UB-Mannheim/tesseract/wiki), отметив при установке язык **Russian**.
   `ScriptPy/main.py` автоматически ищет `tesseract.exe` в `ScriptPy\Tesseract-OCR\tesseract.exe`, `C:\Program Files\Tesseract-OCR\tesseract.exe` или в `PATH`.
2. Соберите проект и установите Python-зависимости:
   ```powershell
   dotnet build HelpaOCR.sln
   cd HelpaOCR\bin\Debug\net8.0\ScriptPy
   python -m venv .venv
   .venv\Scripts\pip install -r requirements.txt
   ```
3. Запустите:
   ```powershell
   .\HelpaOCR\bin\Debug\net8.0\HelpaOCR.exe
   # или сразу в режим выделения:
   .\HelpaOCR\bin\Debug\net8.0\HelpaOCR.exe --capture
   ```

</details>

<details>
<summary><b>macOS</b></summary>

1. Установите Tesseract через Homebrew:
   ```bash
   brew install tesseract tesseract-lang
   ```
2. Соберите проект и установите Python-зависимости:
   ```bash
   dotnet build HelpaOCR.sln
   cd HelpaOCR/bin/Debug/net8.0/ScriptPy
   python3 -m venv .venv
   .venv/bin/pip install -r requirements.txt
   ```
3. Запустите приложение:
   ```bash
   ./HelpaOCR/bin/Debug/net8.0/HelpaOCR
   ```
   При первом снимке откройте **System Settings → Privacy & Security → Screen Recording** и разрешите доступ.

</details>

---

## Интеграция с GNOME (Linux)

- **Ярлык в меню приложений** (`~/.local/share/applications/helpaocr.desktop`):
  ```ini
  [Desktop Entry]
  Type=Application
  Name=HelpaOCR
  Comment=Захват экрана и распознавание текста (OCR)
  Exec=/path/to/HelpaOCR/HelpaOCR/bin/Debug/net8.0/HelpaOCR
  Icon=/path/to/HelpaOCR/HelpaOCR/Assets/helpaocr.png
  Terminal=false
  Categories=Utility;Graphics;
  StartupWMClass=HelpaOCR
  ```
- **Горячие клавиши:**
  - В GNOME комбинацию можно задать прямо в приложении (**Настройки → Комбинация запуска → Сохранить**) — она автоматически регистрируется через `gsettings` в слоте `.../custom-keybindings/helpaocr/` на запуск `HelpaOCR --capture`.
  - Либо вручную (*Настройки GNOME → Клавиатура → Комбинации клавиш*):
    - Меню приложения: `/path/to/HelpaOCR/HelpaOCR/bin/Debug/net8.0/HelpaOCR`
    - Быстрый захват: `/path/to/HelpaOCR/HelpaOCR/bin/Debug/net8.0/HelpaOCR --capture`

---

## Конфигурация

Файл `appconfig.json` создаётся рядом с исполняемым файлом автоматически:

```json
{
  "OCREngine": 0,
  "OCRLanguage": "eng+rus",
  "LaunchKeyCombination": ""
}
```

- `OCREngine`: `0` (`TesseractOCR`)
- `OCRLanguage`: `"eng"`, `"rus"` или `"eng+rus"`
