PEAK Quest Builder
==================

[EN] Builds a standalone VR version of PEAK for Meta Quest 3 and 3S from your own copy of the game.
[RU] Сборщик автономной VR-версии PEAK для Meta Quest 3 и 3S из вашей копии игры. (Русский текст ниже.)


ENGLISH
-------

The builder puts together PEAK with the PeakVR VR mod (by Andrey04o, https://github.com/Andrey04o/PeakVR) for Meta
Quest 3 and 3S from your copy of the game on Steam. It all happens on your computer; the game's files are not sent
anywhere.
Source code, new versions and issues: https://github.com/Dobutsu/peak-quest-vr

You need
- Windows 10 or 11 (64-bit), 16 GB of RAM, about 80 GB of free disk space.
- PEAK from Steam, updated to the latest version (the one your friends play).
- A Meta Quest 3 or 3S in developer mode with about 16 GB free (the game and its 208 daily levels), and a USB cable.
- A free Unity account (once).

How to build
1. Unzip anywhere and run PeakQuestBuilder.exe.
   If Windows says "Windows protected your PC", click "More info" → "Run anyway".
2. Check that the builder found the game, or choose the game's folder yourself.
3. Click "Build APK" and accept the licenses. The builder downloads Unity and everything else. It also offers to
   exclude its working folder from Windows Defender scanning, which makes builds faster; you can say no.
4. When asked, sign in to Unity Hub with a free Unity account, then come back to the builder.
5. The first build takes 2–3 hours on a fast computer and 5 or more on a slower one, plus the downloads: the levels
   are converted for the headset and Unity imports the game's data once. Leave it running; if you stop it, the next
   build continues from there.
6. Connect the headset with the cable and click "Install on the headset". The game goes on first, then the levels
   (seven files of about 2 GB: 10–20 minutes over USB 3). On the headset, the game is in the Library under
   "Unknown Sources".

Updates
- When a new version comes out, the builder offers to update itself and rebuilds the APK (20 minutes to an hour).
- After the game itself updates on Steam, rebuild too: otherwise you cannot play with friends on PC.

Uninstall
- Click "Uninstall…" in the builder. It removes the game from the headset (your saves are copied to the desktop
  first), its working folder and the Defender exclusion. Unity Hub and Unity are removed in Windows Settings → Apps.
  Then delete the builder's folder.

Please note
- Do not share the APK or the levels: they contain the game's files. Everyone builds their own.
- Playing with friends: log in to Steam in the headset (main menu → Steam button). Friends on PC play the normal game;
  join them with the room code. It is an unofficial Steam client: Steam's rules do not allow third-party clients; the
  risk for your account is small, but it is there.
- If something goes wrong, click "Create report" and send the zip from your desktop.

Developer mode on the Quest: Meta Horizon app on your phone → Devices → your headset → Headset settings → Developer
mode. It needs a free developer organization on developers.meta.com.
If the headset does not show up over USB, install the Oculus ADB Drivers:
https://developers.meta.com/horizon/downloads/package/oculus-adb-drivers/


РУССКИЙ
-------

Программа собирает PEAK с VR-модом PeakVR (автор Andrey04o, https://github.com/Andrey04o/PeakVR) для Meta Quest 3
и 3S из вашей копии игры в Steam. Сборка идёт на вашем компьютере, файлы игры никуда не отправляются.
Исходный код, новые версии и вопросы: https://github.com/Dobutsu/peak-quest-vr

Что нужно
- Windows 10 или 11 (64-бит), 16 ГБ памяти, около 80 ГБ свободного места на диске.
- PEAK из Steam, обновлённая до последней версии (как у друзей).
- Meta Quest 3 или 3S в режиме разработчика, на шлеме около 16 ГБ свободного места (игра и её 208 ежедневных
  уровней), и USB-кабель.
- Бесплатный аккаунт Unity (понадобится один раз).

Как собрать
1. Распакуйте архив в любую папку и запустите PeakQuestBuilder.exe.
   Если Windows покажет «Система Windows защитила ваш компьютер», нажмите «Подробнее» → «Выполнить в любом случае».
2. Проверьте, что программа нашла игру, или укажите папку игры вручную.
3. Нажмите «Собрать APK» и примите лицензии. Программа сама скачает Unity и всё остальное. Ещё она предложит
   исключить свою рабочую папку из проверки Защитником Windows, чтобы сборка шла быстрее; можно отказаться.
4. Когда программа попросит, войдите в Unity Hub с бесплатным аккаунтом Unity и вернитесь в программу.
5. Первая сборка занимает 2–3 часа на быстром компьютере и от 5 часов на медленном, плюс время на загрузки: один
   раз уровни конвертируются для шлема и Unity импортирует данные игры. Не прерывайте её; если всё же остановить,
   следующая сборка продолжит с того же места.
6. Подключите шлем кабелем и нажмите «Установить на шлем». Сначала ставится игра, потом уровни (семь файлов примерно
   по 2 ГБ: 10–20 минут по USB 3). В шлеме игра лежит в Библиотеке, в разделе «Неизвестные источники».

Обновления
- Когда выходит новая версия, программа предлагает обновиться и пересобирает APK (от 20 минут до часа).
- После обновления самой игры в Steam тоже пересоберите APK, иначе не получится играть с друзьями на ПК.

Удаление
- Нажмите «Удалить…» в программе. Она удалит игру со шлема (сохранения сначала копируются на рабочий стол), свою
  рабочую папку и исключение Защитника. Unity Hub и Unity удаляются в Параметрах Windows → Приложения. Затем удалите
  папку программы.

Обратите внимание
- Не раздавайте APK и уровни: в них файлы игры. Каждый собирает свою копию.
- Игра с друзьями: войдите в Steam в шлеме (главное меню → кнопка Steam). Друзья на ПК играют в обычную игру;
  к ним можно зайти по коду комнаты. Это неофициальный клиент Steam: правила Steam запрещают сторонние клиенты;
  риск для аккаунта небольшой, но он есть.
- Если что-то пошло не так, нажмите «Создать отчёт» и пришлите zip с рабочего стола.

Режим разработчика на Quest: приложение Meta Horizon на телефоне → Устройства → ваш шлем → Настройки шлема → Режим
разработчика. Для него нужна бесплатная организация разработчика на developers.meta.com.
Если шлем не виден по USB, установите Oculus ADB Drivers:
https://developers.meta.com/horizon/downloads/package/oculus-adb-drivers/
