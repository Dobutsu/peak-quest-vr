PEAK VR for Quest 3 / Quest 3S (a test build)

What is in this folder
  *.apk           the game
  maps\           the levels (about 13 GB; PEAK keeps its 208 levels apart from the game, the APK cannot hold them)
  install.bat     Windows: installs the game and copies the levels
  install.sh      macOS / Linux: the same (run ./install.sh in a terminal)
  get-logs.*      saves the logs into one zip, to send back (after a crash or a play)
  bench.*         measures the frame rate on a few levels (about 10 minutes), to send back

Once: the headset
  1. Developer mode: in the Meta Horizon phone app, Menu > Devices > the headset > Headset settings > Developer
     mode: on (it asks for a free developer account at developers.meta.com the first time).
  2. Connect the headset to the computer by USB and accept "Allow USB debugging" inside the headset.

Once: adb
  Windows: download https://developer.android.com/tools/releases/platform-tools and unpack the platform-tools
  folder here, next to install.bat. macOS: brew install android-platform-tools.

Install
  Run install.bat (or ./install.sh). The first run copies 13 GB: 10-20 minutes. Running it again is safe:
  the game installs over itself and the levels already copied are skipped. Then start PEAK VR in the headset's
  library (Unknown sources).

Do not uninstall the game to update it: uninstalling deletes the copied levels. Install over it.

Settings worth knowing
  In the game: the menu > VR Settings > VR Graphics: SpaceWarp (on by default: 36 frames a second made into 72 by
  the headset; if an older build was installed before, the setting keeps what it had: switch it on there once),
  View Distance (250 m by default), FPS Counter.

No Steam login
  Without a Steam login the game goes offline by itself; log in from the main menu's STEAM button to play online.

Logs (after a crash, a freeze, a slow spot, or just after a play)
  The game writes its own log on the headset at every start (errors, the frame rate and where you were every
  15 seconds); the last 10 starts are kept. Connect the headset and run get-logs.bat (or ./get-logs.sh): it makes
  logs-<date>.zip here with those logs, the system's log and the headset's details. Send that zip, and say what you
  saw and about when. After a crash run it before starting the game again: the system's log only holds a few minutes.

Measuring the frame rate
  With the game installed and the headset on the cable, run bench.bat (or ./bench.sh), put the headset on with
  both controllers awake (the game asks for controllers at its start) and wait: the game starts by itself, loads a level and goes through its
  parts for about 10 minutes, then quits. A bench-<date>.zip appears next to the script: send it back. If the game
  crashes on the way, the zip still holds the logs.
