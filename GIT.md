# Git: одна история проекта на всех ПК

Эта папка («Работа с документами») — единственное место исходников BF1-Bots-Extra.

## Что где лежит

- `BF1-Bots-Extra\` — пакет (меню, установщик, моды, README).
- `tools\src` — исходники инструментов: Export*.cs и другие.
- `tools\build.ps1` — собирает их в `E:\Mods\BF1-tools\run`. Там же копия Frosty; ни она, ни exe в git не попадают.
- `tools\scripts\makezip.py` — собирает архив для раздачи:

  ```
  python -I tools\scripts\makezip.py "<эта папка>"
  ```
- `tools\recipes` — списки правок: стойки Синая, элиты, элитные боты.
- `BF1_*.bat` — ярлыки запуска для тестов.

## Чего в git нет и не должно быть (см. `.gitignore`)

- Бот-мод, файлы игры, `config.txt` с почтой и паролем EA, журналы игры.
- Всё, что меню создаёт на каждом ПК: `menu.ini`, `settings.json`, `weapons.txt`, `work\`, `2-play.bat`.
- Моды, которые делаются на месте:
  - `BF1-Bots-Extra-Weapons.fbmod`;
  - `BF1-Bot-Elite-Deploy.fbmod` — его делает ИИ-патч из файлов игры.
- Архив `.zip`.

История лежит в **закрытом** репозитории `BF1-Bots-Extra` на GitHub (с 10 декабря 2026). Открывать его нельзя: в записях истории стоит почта авторов.

**Открытая копия** (с 18 декабря 2026, решение пользователя: проект должен жить и без него): `BF1-Bots-Extra-Source`. Та же история, но без почты, имени пользователя Windows и личных файлов (запускалки `BF1_*.bat`, записка для второго ПК, картинки старого меню). Обновлять после каждого выпуска:

```
python -I tools/scripts/public-source.py . <новая пустая папка>/public.git public-words.local.txt
git -C <та же папка>/public.git push https://github.com/<аккаунт>/BF1-Bots-Extra-Source.git main
```

`public-words.local.txt` (в git не попадает): слова, которых не должно быть в открытой копии, по одному в строке, сейчас имя пользователя Windows. Отправлять только при ответе `personal data: none`. Список слов на всех ПК должен быть один и тот же, иначе история разойдётся. Чужие изменения из открытой копии переносить сюда заплаткой (`git format-patch` / `git am`).

## Через GitHub (основной способ)

Нужны Git и GitHub CLI (`winget install --id GitHub.cli -e`) и вход в свой аккаунт: `gh auth login` (GitHub.com → HTTPS → Login with a web browser).

- Первый раз на ПК (в папке, где должен лежать проект):

  ```
  gh repo clone BF1-Bots-Extra BF1-git
  ```
- Если проект на ПК уже есть со старой историей: в его папке

  ```
  git remote add origin https://github.com/<аккаунт>/BF1-Bots-Extra.git
  git pull origin main
  git branch -u origin/main
  ```
- Каждый раз: перед работой `git pull`, после коммитов `git push`.

После переноса вернуть на место то, чего нет в git (список выше). Наша переписка с Claude не переносится: всё нужное записано в `docs/NOTES.md` и `PLAN.md`.

## Без интернета: через файл bundle


### Первый раз на старом ПК

1. На этом ПК:

   ```
   git bundle create D:\bf1.bundle --all
   ```
2. Перенести `bf1.bundle` (флешка, архив).
3. На старом ПК:

   ```
   git clone D:\bf1.bundle "Работа с документами"
   ```

   Потом вернуть туда на место то, чего нет в git:
   - `menu.ini`;
   - `BF1-Bot-Elite-Deploy.fbmod` (сделать заново инструментом ИИ-патча).

### Когда поработали на старом ПК

1. На старом ПК:

   ```
   git bundle create D:\bf1-old.bundle main
   ```
2. На этом ПК:

   ```
   git pull D:\bf1-old.bundle main
   ```

   Git сам сольёт изменения. Если один и тот же кусок правили на обоих ПК, он покажет конфликт: тогда попросить Claude разобрать.

Главное правило: перед работой на другом ПК сначала забрать туда свежую историю (`git pull` или bundle), а после работы отдать её обратно (`git push` или bundle).
