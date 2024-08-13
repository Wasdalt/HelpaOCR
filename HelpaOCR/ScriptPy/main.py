import json
import os
import sys
import cv2
import numpy as np
import pytesseract


def load_grayscale(image_path: str) -> np.ndarray:
    img = cv2.imread(image_path, cv2.IMREAD_UNCHANGED)
    if img is None:
        raise FileNotFoundError(f"Не удалось открыть изображение: {image_path}")

    if img.ndim == 2:
        return img

    if img.shape[2] == 4:
        alpha = img[:, :, 3:4].astype(np.float32) / 255.0
        bgr = img[:, :, :3].astype(np.float32)
        bg = np.full_like(bgr, 255.0)
        composited = (bgr * alpha + bg * (1.0 - alpha)).astype(np.uint8)
        return cv2.cvtColor(composited, cv2.COLOR_BGR2GRAY)

    return cv2.cvtColor(img, cv2.COLOR_BGR2GRAY)


def recognize_text(image_path: str, language: str) -> str:
    gray = load_grayscale(image_path)

    # Определяем фон по краям фрагмента: на тёмной теме инвертируем в чёрный текст на белом
    border = np.concatenate([gray[0, :], gray[-1, :], gray[:, 0], gray[:, -1]])
    if float(np.median(border)) < 128.0:
        gray = 255 - gray

    h, w = gray.shape
    scale = 2 if max(h, w) < 1600 else 1
    upscaled = (
        cv2.resize(gray, (w * scale, h * scale), interpolation=cv2.INTER_LANCZOS4)
        if scale > 1
        else gray
    )

    # Используем медиану краёв для бесшовных отступов без резкого контраста на тёмных темах
    up_border = np.concatenate([upscaled[0, :], upscaled[-1, :], upscaled[:, 0], upscaled[:, -1]])
    pad_value = int(np.median(up_border))
    padded = cv2.copyMakeBorder(upscaled, 30, 30, 30, 30, cv2.BORDER_CONSTANT, value=pad_value)

    custom_config = r"--oem 1 --psm 6 --dpi 300 -c preserve_interword_spaces=1"
    return pytesseract.image_to_string(padded, lang=language, config=custom_config)


if __name__ == "__main__":
    if len(sys.argv) < 2:
        print("Использование: python main.py <путь_к_изображению>")
        sys.exit(1)

    image_path = sys.argv[1]
    config_path = os.path.join(os.path.dirname(__file__), "..", "appconfig.json")

    language = "eng+rus"
    if os.path.exists(config_path):
        try:
            with open(config_path, "r", encoding="utf-8") as config_file:
                config = json.load(config_file)
                language = config.get("OCRLanguage", "eng+rus") or "eng+rus"
        except json.JSONDecodeError:
            print("Ошибка при чтении конфигурационного файла.", file=sys.stderr)
            sys.exit(1)

    lang_map = {"en": "eng", "ru": "rus", "en+ru": "eng+rus", "ru+en": "eng+rus", "rus+eng": "eng+rus"}
    language = lang_map.get(language, language)

    if sys.platform == "win32":
        local_tess = os.path.join(os.path.dirname(__file__), "Tesseract-OCR", "tesseract.exe")
        prog_tess = r"C:\Program Files\Tesseract-OCR\tesseract.exe"
        if os.path.exists(local_tess):
            pytesseract.pytesseract.tesseract_cmd = local_tess
        elif os.path.exists(prog_tess):
            pytesseract.pytesseract.tesseract_cmd = prog_tess

    recognized_text = recognize_text(image_path, language)
    print(recognized_text)
