"""Сливает переводы ru_NN.json с кусками zh_NN.json в словарь dict_NN.json.

Использование: python -I -X utf8 merge.py <папка zh> <папка ru> <папка dict>
Словарь dict_NN.json: {"кусок": "перевод"}, порядок номеров сохраняется.
Если есть ошибки, ничего не пишется, ошибки печатаются по номерам, код выхода 1.
"""
import json
import re
import sys
from pathlib import Path

HAN = re.compile(r"[\u3000-\u303f\u4e00-\u9fff\uff00-\uffef]")


def load(path):
    with open(path, encoding="utf-8") as f:
        return json.load(f)


def by_number(key):
    return (len(key), key)


def main():
    if len(sys.argv) != 4:
        print("usage: merge.py <папка zh> <папка ru> <папка dict>")
        return 2
    zh_dir, ru_dir, dict_dir = (Path(p) for p in sys.argv[1:4])

    zh_files = sorted(zh_dir.glob("zh_*.json"))
    if not zh_files:
        print(f"error: нет zh_*.json в {zh_dir}")
        return 1

    errors = []
    merged = {}
    total = 0
    zh_names = set()
    for zh_path in zh_files:
        nn = zh_path.name[len("zh_"):-len(".json")]
        zh_names.add(f"ru_{nn}.json")
        ru_path = ru_dir / f"ru_{nn}.json"
        if not ru_path.exists():
            errors.append(f"{nn}: нет файла {ru_path.name}")
            continue
        try:
            zh = load(zh_path)
            ru = load(ru_path)
        except (OSError, ValueError) as exc:
            errors.append(f"{nn}: файл не читается: {exc}")
            continue
        if not isinstance(zh, dict) or not isinstance(ru, dict):
            errors.append(f"{nn}: не объект {{номер: текст}}")
            continue

        zh_keys = set(zh)
        ru_keys = set(ru)
        for num in sorted(zh_keys - ru_keys, key=by_number):
            errors.append(f"{nn} {num}: нет перевода")
        for num in sorted(ru_keys - zh_keys, key=by_number):
            errors.append(f"{nn} {num}: лишний перевод, нет куска")

        part = {}
        for num in sorted(zh_keys & ru_keys, key=by_number):
            value = ru[num]
            source = zh[num]
            if not isinstance(value, str) or not value.strip():
                errors.append(f"{nn} {num}: пустой перевод")
                continue
            if not isinstance(source, str):
                errors.append(f"{nn} {num}: кусок не строка")
                continue
            if HAN.search(value):
                errors.append(f"{nn} {num}: в переводе остались иероглифы: {value}")
                continue
            part[source] = value
            total += 1
        merged[nn] = part

    for ru_path in sorted(ru_dir.glob("ru_*.json")):
        if ru_path.name not in zh_names:
            errors.append(f"{ru_path.name}: нет парного zh_{ru_path.name[3:]}")

    if errors:
        for line in errors:
            print(f"error: {line}")
        return 1

    dict_dir.mkdir(parents=True, exist_ok=True)
    for nn, part in merged.items():
        with open(dict_dir / f"dict_{nn}.json", "w", encoding="utf-8") as f:
            json.dump(part, f, ensure_ascii=False, indent=1)
    print(f"merged {total}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
