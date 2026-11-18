@echo off
rem PEAK VR for Pico: installs the APK next to this file and copies the levels from maps\ to the headset.
rem Run it again at any time: the APK installs over the old one (the levels stay), only missing or changed level
rem files are copied. Needs adb (Android platform-tools, unpacked next to this file or on PATH) and the headset
rem connected by USB with USB debugging on.
rem   install.bat              install the game and copy the levels
rem   install.bat --levels     only copy the levels
rem   install.bat <file.apk>   install that APK (when the folder holds several)
rem With two APKs here, one "-noasw" (no SpaceWarp, for a Pico 4) and one without (SpaceWarp, for a Pico 4 Ultra),
rem the headset's GPU picks: an Adreno 740 is a 4 Ultra.
setlocal enabledelayedexpansion
set "HERE=%~dp0"
set "PACKAGE=io.peakvr.quest"
set "REMOTE=/sdcard/Android/data/%PACKAGE%/files/maps"

rem adb from platform-tools\ next to this file, else from PATH; called bare, so no quoted path in for /f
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

if /i "%~1"=="--levels" goto levels
set "APK="
if "%~1"=="" goto pickapk
if exist "%~f1" set "APK=%~f1"
if not defined APK if exist "%HERE%%~nx1" set "APK=%HERE%%~nx1"
if not defined APK echo No such APK: %~1& goto fail
goto install

:pickapk
set /a N=0
for %%f in ("%HERE%*.apk") do (
    set "APK=%%~ff"
    set /a N+=1
)
if %N%==0 (
    echo No .apk next to this file.
    goto fail
)
if %N%==1 goto install
rem Several: the headset's GPU picks (an Adreno 740 is a Pico 4 Ultra)
set "APK="
set "WANT="
adb shell "dumpsys SurfaceFlinger | grep -m1 GLES" > "%TEMP%\peak-gpu.txt" 2>nul
type "%TEMP%\peak-gpu.txt"
findstr /c:"Adreno" "%TEMP%\peak-gpu.txt" >nul && set "WANT=noasw"
findstr /r /c:"Adreno.*740" "%TEMP%\peak-gpu.txt" >nul && set "WANT=ultra"
if "%WANT%"=="ultra" echo A Pico 4 Ultra: the SpaceWarp build.
if "%WANT%"=="noasw" echo A Pico 4: the build without SpaceWarp ^(-noasw^).
for %%f in ("%HERE%*.apk") do (
    set "NAME=%%~nf"
    if "!NAME:-noasw=!"=="!NAME!" (
        if "!WANT!"=="ultra" set "APK=%%~ff"
    ) else (
        if "!WANT!"=="noasw" set "APK=%%~ff"
    )
)
if defined APK goto install
echo Which one?
set /a N=0
for %%f in ("%HERE%*.apk") do (
    set /a N+=1
    set "APK!N!=%%~ff"
    echo   !N!. %%~nxf
)
set "PICK="
set /p "PICK=Number: "
if defined PICK set "APK=!APK%PICK%!"
if not defined APK echo No such number.& goto fail

:install
echo Installing %APK% ^(a minute or two^)...
rem -g grants the microphone up front: the system's permission prompt at the first start crashes VR games on Pico
adb install -r -g "%APK%" > "%TEMP%\peak-install.txt" 2>&1
set "RC=%ERRORLEVEL%"
type "%TEMP%\peak-install.txt"
if not "%RC%"=="0" (
    findstr /c:"INSTALL_FAILED_UPDATE_INCOMPATIBLE" "%TEMP%\peak-install.txt" >nul && (
        echo An older PEAK VR signed with another key is installed. Remove it ^(this deletes its levels too^):
        echo   adb uninstall %PACKAGE%
        echo then run this file again.
    )
    goto fail
)
echo Installed.

:levels
if not exist "%HERE%maps\*.assetBundle" (
    echo No levels in the maps folder: the game's main menu works, the levels do not.
    goto fail
)
adb shell mkdir -p "%REMOTE%"
for %%f in ("%HERE%maps\*.assetBundle") do (
    set "HAVE="
    for /f "delims=" %%h in ('adb shell stat -c %%s %REMOTE%/%%~nxf 2^>nul') do set "HAVE=%%h"
    if "!HAVE!"=="%%~zf" (
        echo %%~nxf: already there
    ) else (
        echo %%~nxf: copying...
        adb push "%%~ff" "%REMOTE%/%%~nxf"
        if errorlevel 1 goto fail
    )
)
echo Done. Start PEAK VR from the headset's library ^(Unknown sources^).
pause
exit /b 0

:fail
pause
exit /b 1
