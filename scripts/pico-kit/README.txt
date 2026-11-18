PEAK VR for Pico 4 / Pico 4 Ultra

What is in this folder
  *.apk           the game: two builds, install picks the one for your headset
                    ...-noasw-...apk   Pico 4: no SpaceWarp
                    the other one      Pico 4 Ultra: Application SpaceWarp (needs system 5.11 or later);
                                       if it crashes at start, install the -noasw one: install.bat <its file name>
  maps\           the levels (about 13 GB; PEAK keeps its 208 levels apart from the game, the APK cannot hold them)
  install.bat     Windows: installs the game and copies the levels
  install.sh      macOS / Linux: the same (run ./install.sh in a terminal)
  get-logs.*      saves the logs into one zip, to send back (after a crash or a play)
  bench.*         measures the frame rate on a few levels (about 10 minutes), to send back

Once: the headset
  1. Settings > General > About: click "Software Version" several times until Developer mode is on.
  2. Settings > Developer: turn on USB debugging.
  3. Connect the headset to the computer by USB and accept "Allow USB debugging" inside the headset.

Once: adb
  Windows: download https://developer.android.com/tools/releases/platform-tools and unpack the platform-tools
  folder here, next to install.bat. macOS: brew install android-platform-tools.

Install
  Run install.bat (or ./install.sh). The first run copies 13 GB: 10-20 minutes. Running it again is safe:
  the game installs over itself and the levels already copied are skipped. Then start PEAK VR in the headset's
  library (Unknown sources).

On Chinese firmware the headset may say "No internet info in the local cache, make sure you are connected to
the internet" instead of starting the game: that is the system, not the game. Connect to the internet (a VPN
helped one tester) and start it again.

Do not uninstall the game to update it: uninstalling deletes the copied levels. Install over it.

SpaceWarp (Pico 4 Ultra build)
  On by default: the game draws 36 frames a second and the headset makes the 72. VR Graphics > SpaceWarp switches
  it off (and on: an earlier build of this game installed before keeps its "off" until you switch it). Look for smeared or doubled edges when you turn your head or things move: say if you see them.

Lighter or sharper picture
  On a Pico 4 the game starts with a light render: scale 0.7, MSAA 1x, no real-time shadows. To change it, put a
  file pico-profile.txt with lines like these into Android/data/io.peakvr.quest/files/ and restart the game:
    scale=0.7
    msaa=1
    shadows=0
  (msaa 1, 2 or 4; shadows in metres, 0 = none). adb push pico-profile.txt /sdcard/Android/data/io.peakvr.quest/files/

No Steam login
  Without a Steam login the game goes offline by itself; log in from the main menu's STEAM button to play online.

Logs (after a crash, a freeze, a slow spot, or just after a play)
  The game writes its own log on the headset at every start (errors, the frame rate and where you were every
  15 seconds); the last 10 starts are kept. Connect the headset and run get-logs.bat (or ./get-logs.sh): it makes
  logs-<date>.zip here with those logs, the system's log and the headset's details. Send that zip, and say what you
  saw and about when. After a crash run it before starting the game again: the system's log only holds a few minutes.

Measuring the frame rate
  With the game installed and the headset on the cable, run bench.bat (or ./bench.sh), put the headset on (or
  cover the sensor between the lenses) and wait: the game starts by itself, loads a level and goes through its
  parts for about 10 minutes, then quits. A bench-<date>.zip appears next to the script: send it back. If the game
  crashes on the way, the zip still holds the logs.
