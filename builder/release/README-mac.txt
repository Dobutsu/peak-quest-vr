PEAK Quest Builder for Mac
==========================

[EN] Builds a standalone VR version of PEAK for Meta Quest 3 / 3S and Pico 4 / 4 Ultra from your own copy of the game.
[RU] Сборщик автономной VR-версии PEAK для Meta Quest 3 / 3S и Pico 4 / 4 Ultra из вашей копии игры. (Русский текст ниже.)


ENGLISH
-------

The builder puts together PEAK with the PeakVR VR mod (by Andrey04o, https://github.com/Andrey04o/PeakVR) for Meta
Quest 3 / 3S and Pico 4 / 4 Ultra from your copy of the game on Steam. It all happens on your Mac; the game's files are not
sent anywhere. Source code, new versions and issues: https://github.com/Dobutsu/peak-quest-vr

You need
- A Mac with Apple Silicon (M1 or newer), macOS 12 or later, 16 GB of RAM, about 100 GB of free disk space (the game itself is 16 GB).
- PEAK on your Steam account. It has no Mac version, so the builder downloads the Windows one with SteamCMD,
  Valve's official command-line Steam client (or finds it in CrossOver/Whisky, or you choose its folder).
- A Meta Quest 3 / 3S or Pico 4 / 4 Ultra in developer mode with about 16 GB free (the game and its 208 daily levels), and a USB-C
  cable.
- A free Unity account (once).

Opening the builder the first time
The builder is not notarized by Apple, so macOS refuses to open it at first:
1. Unzip, move PeakQuestBuilder.app to Applications (or anywhere) and double-click it. macOS says it cannot verify it.
2. Open System Settings → Privacy & Security, scroll down to "PeakQuestBuilder was blocked" and click "Open Anyway",
   then confirm. From then on it opens normally.
(Or in Terminal: xattr -dr com.apple.quarantine /Applications/PeakQuestBuilder.app)

How to build
1. If the builder did not find the game, click "Download with SteamCMD…" and enter your Steam account name. When
   SteamCMD asks, enter the password and the Steam Guard code (or approve the login in the Steam Mobile app). They go
   to Steam only; SteamCMD remembers the login, so game updates later ask for nothing. About 16 GB is downloaded.
   SteamCMD is an Intel program: if macOS asks to install Rosetta, agree.
2. Click "Build APK" and accept the licenses. The builder downloads Unity and everything else.
3. When asked, sign in with a free Unity account in your browser, then come back to the builder.
4. The first build takes 1.5–2 hours on an M1 Pro or newer, plus the downloads: the levels are converted for the
   headset and Unity imports the game's data once. Leave it running; if you stop it, the next build continues from
   there.
5. Connect the headset with the cable and click "Install on the headset". The game goes on first, then the levels
   (seven files of about 2 GB: 10–20 minutes). On the headset, the game is in the Library under "Unknown Sources".

Updates
- When a new version comes out, the builder offers to update itself and rebuilds the APK.
- After the game updates on Steam, click "Download with SteamCMD…" again (it fetches only what changed) and rebuild:
  otherwise you cannot play with friends on PC.

Please note
- Do not share the APK or the levels: they contain the game's files. Everyone builds their own.
- Playing with friends: log in to Steam in the headset (main menu → Steam button). It is an unofficial Steam client:
  Steam's rules do not allow third-party clients; the risk for your account is small, but it is there.
- If something goes wrong, click "Create report" and send the zip from your desktop.

Pico 4 / 4 Ultra: the same APK. The builder makes the Quest version and converts it with ovrport
(https://github.com/ovrport/app, GPL-3.0), downloading ovrport and Java 17 for that; the APK picks the headset's own
runtime when it starts. Over a Quest-only APK from an older builder the game is reinstalled once (another signing
key): the builder keeps your saves and the levels on the headset. Developer mode on the Pico: Settings → General →
About, tap "Software version" 7 times, then Settings → Developer → USB debugging.


РУССКИЙ
-------

Программа собирает PEAK с VR-модом PeakVR (автор Andrey04o, https://github.com/Andrey04o/PeakVR) для Meta Quest 3
/ 3S и Pico 4 / 4 Ultra из вашей копии игры в Steam. Сборка идёт на вашем Mac, файлы игры никуда не отправляются.
Исходный код, новые версии и вопросы: https://github.com/Dobutsu/peak-quest-vr

Что нужно
- Mac на Apple Silicon (M1 или новее), macOS 12 или новее, 16 ГБ памяти, около 100 ГБ свободного места (сама игра 16 ГБ).
- PEAK на вашем аккаунте Steam. Версии для Mac у игры нет, поэтому билдер скачивает Windows-версию через
  SteamCMD, официальный консольный клиент Steam от Valve (или находит её в CrossOver/Whisky, или вы указываете папку).
- Meta Quest 3 / 3S или Pico 4 / 4 Ultra в режиме разработчика, на шлеме около 16 ГБ свободного места (игра и её 208 ежедневных
  уровней), и кабель USB-C.
- Бесплатный аккаунт Unity (понадобится один раз).

Первый запуск
Билдер не нотаризован Apple, поэтому сначала macOS откажется его открыть:
1. Распакуйте архив, перенесите PeakQuestBuilder.app в «Программы» (или куда угодно) и откройте двойным щелчком.
   macOS скажет, что не может проверить приложение.
2. Откройте Системные настройки → Конфиденциальность и безопасность, внизу у «PeakQuestBuilder заблокировано»
   нажмите «Всё равно открыть» и подтвердите. Дальше он открывается как обычно.
(Или в Терминале: xattr -dr com.apple.quarantine /Applications/PeakQuestBuilder.app)

Как собрать
1. Если билдер не нашёл игру, нажмите «Скачать через SteamCMD…» и введите имя аккаунта Steam. Когда SteamCMD спросит,
   введите пароль и код Steam Guard (или подтвердите вход в мобильном приложении Steam). Они уходят только в Steam;
   SteamCMD запоминает вход, и для обновлений игры потом ничего вводить не нужно. Скачается около 16 ГБ.
   SteamCMD — программа для Intel: если macOS предложит установить Rosetta, согласитесь.
2. Нажмите «Собрать APK» и примите лицензии. Программа сама скачает Unity и всё остальное.
3. Когда попросят, войдите в бесплатный аккаунт Unity в браузере и вернитесь в программу.
4. Первая сборка идёт 1,5–2 часа на M1 Pro и новее, плюс загрузки: один раз уровни конвертируются для шлема и Unity
   импортирует данные игры. Не выключайте; если остановить, следующая сборка продолжит с того же места.
5. Подключите шлем кабелем и нажмите «Установить на шлем». Сначала ставится игра, потом уровни (семь файлов примерно
   по 2 ГБ: 10–20 минут). В шлеме игра будет в Библиотеке, в «Неизвестных источниках».

Обновления
- Когда выйдет новая версия, программа предложит обновиться и пересоберёт APK.
- После обновления игры в Steam снова нажмите «Скачать через SteamCMD…» (скачается только изменённое) и пересоберите:
  иначе не получится играть с друзьями на ПК.

Важно
- Не раздавайте APK и уровни: в них файлы игры. Каждый собирает свой.
- Игра с друзьями: войдите в Steam в шлеме (главное меню → кнопка Steam). Это неофициальный клиент Steam: правила
  Steam не разрешают сторонние клиенты; риск для аккаунта небольшой, но он есть.
- Если что-то пошло не так, нажмите «Создать отчёт» и пришлите zip с рабочего стола.

Pico 4 / 4 Ultra: та же APK. Программа собирает версию для Quest и переделывает её программой ovrport
(https://github.com/ovrport/app, GPL-3.0), для этого скачивает ovrport и Java 17; при запуске APK сам выбирает
среду шлема. Поверх APK только для Quest от старой версии программы игра один раз переустанавливается (другой ключ
подписи): сохранения и уровни на шлеме программа сберегает. Режим разработчика на Pico: Настройки → Общие →
О устройстве, 7 раз нажмите «Версия ПО», затем Настройки → Разработчик → Отладка по USB.
