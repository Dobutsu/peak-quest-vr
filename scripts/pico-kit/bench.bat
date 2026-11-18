@echo off
rem PEAK VR for Pico: runs the performance benchmark on the headset and collects
rem the results into a zip next to this file to send back.
setlocal enabledelayedexpansion
set "HERE=%~dp0"
set "PACKAGE=io.peakvr.quest"
set "FILES=/sdcard/Android/data/%PACKAGE%/files"

if exist "%HERE%platform-tools\adb.exe" set "PATH=%HERE%platform-tools;%PATH%"
where adb >nul 2>&1
if errorlevel 1 (
    echo adb not found. Download Android platform-tools:
    echo   https://developer.android.com/tools/releases/platform-tools
    echo and unpack the platform-tools folder next to this file.
    goto fail
)
set "STATE="
for /f "delims=" %%s in ('adb get-state 2^>^&1') do set "STATE=%%s"
if not "%STATE%"=="device" (
    echo The headset is not ready: %STATE%
    echo Connect it by USB, turn on USB debugging ^(Settings ^> Developer^) and accept the prompt in the headset.
    goto fail
)
for /f "delims=" %%m in ('adb shell getprop ro.product.model') do set "MODEL=%%m"
for /f "delims=" %%v in ('adb shell getprop ro.build.display.id') do set "BUILD=%%v"
echo Headset: %MODEL%, system %BUILD%

echo Stopping any running instance and preparing files...
adb shell am force-stop %PACKAGE%
adb shell "rm -rf %FILES%/views-request %FILES%/views-request.tmp %FILES%/views/out"

echo Starting PEAK VR...
adb shell monkey -p %PACKAGE% -c android.intent.category.LAUNCHER 1 >nul 2>&1
echo Put the headset on (or keep the proximity sensor covered) and wait 60 s...
timeout /t 60 /nobreak >nul

echo Pushing benchmark script...
adb shell "cat > %FILES%/views-request.tmp" < "%HERE%bench-script.txt"
adb shell mv "%FILES%/views-request.tmp" "%FILES%/views-request"

<nul set /p "=Bench running (up to 20 minutes)"
set /a POLL=0
:poll_loop
timeout /t 10 /nobreak >nul
<nul set /p "=."
adb shell "grep -q ' done$' %FILES%/views/out/run.txt" >nul 2>&1
if not errorlevel 1 goto bench_done

set "PID="
for /f "delims=" %%p in ('adb shell pidof %PACKAGE% 2^>nul') do set "PID=%%p"
if not defined PID (
    echo.
    echo The game process stopped before finishing the benchmark: collecting what there is.
    goto bench_done
)
set /a POLL+=1
if %POLL% geq 120 (
    echo.
    echo Timed out waiting for the benchmark, 20 minutes: collecting what there is.
    goto bench_done
)
goto poll_loop

:bench_done
echo.
for /f "delims=" %%d in ('powershell -NoProfile -Command "Get-Date -Format yyyyMMdd-HHmmss"') do set "STAMP=%%d"
set "OUT=%HERE%bench-%STAMP%"
mkdir "%OUT%"
echo Pulling results to bench-%STAMP%...
cd /d "%OUT%"
adb pull "%FILES%/views/out"
adb pull "%FILES%/logs" >nul 2>&1
adb logcat -d -v threadtime > logcat.txt
adb shell getprop > getprop.txt
adb shell dumpsys battery > battery.txt
cd /d "%HERE%"

echo Compressing results...
powershell -NoProfile -Command "Compress-Archive -Path '%OUT%' -DestinationPath '%OUT%.zip' -Force"
adb shell am force-stop %PACKAGE%
echo Saved to %OUT%.zip: please send it back.
pause
exit /b 0

:fail
pause
exit /b 1
