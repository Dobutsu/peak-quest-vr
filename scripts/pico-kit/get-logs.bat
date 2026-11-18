@echo off
rem PEAK VR (Pico and Quest): saves what is needed to find a crash or a slow spot into logs-<date>.zip next to this
rem file: the game's own logs (one per launch, the last 10), the system log (logcat, the crash buffer), the game's VR
rem settings and the device's details. Run it right after a crash or a play, before starting the game again.
setlocal
set "HERE=%~dp0"
set "PACKAGE=io.peakvr.quest"
rem adb from platform-tools\ next to this file, else from PATH; called bare, so no quoted path in for /f
if exist "%HERE%platform-tools\adb.exe" set "PATH=%HERE%platform-tools;%PATH%"
where adb >nul 2>&1
if errorlevel 1 (
    echo adb not found ^(see install.bat^).
    pause
    exit /b 1
)
for /f "delims=" %%d in ('powershell -NoProfile -Command "Get-Date -Format yyyyMMdd-HHmmss"') do set "STAMP=%%d"
set "OUT=%HERE%logs-%STAMP%"
mkdir "%OUT%"
adb pull "/sdcard/Android/data/%PACKAGE%/files/logs" "%OUT%\game" >nul 2>&1 || echo ^(no game logs yet^)
adb pull "/sdcard/Android/data/%PACKAGE%/files/PeakVR/config/com.andrey04o.PeakVR.cfg" "%OUT%\vr-settings.cfg" >nul 2>&1
adb pull "/sdcard/Android/data/%PACKAGE%/files/pico-profile.txt" "%OUT%\pico-profile.txt" >nul 2>&1
adb logcat -d -v threadtime > "%OUT%\logcat.txt"
adb logcat -d -b crash > "%OUT%\crash.txt" 2>nul
(
    adb shell getprop ro.product.model
    adb shell getprop ro.build.display.id
    adb shell getprop ro.build.version.release
    adb shell "dumpsys package %PACKAGE% | grep -E 'versionName|lastUpdateTime'"
    adb shell ls -l "/sdcard/Android/data/%PACKAGE%/files/maps"
    adb shell df -h /sdcard
) > "%OUT%\device.txt" 2>&1
adb shell getprop > "%OUT%\getprop.txt" 2>nul
adb shell dumpsys battery > "%OUT%\battery.txt" 2>nul
powershell -NoProfile -Command "Compress-Archive -Path '%OUT%' -DestinationPath '%OUT%.zip' -Force"
echo Saved to %OUT%.zip: send that file.
pause
