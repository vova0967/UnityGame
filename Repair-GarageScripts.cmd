@echo off
setlocal EnableExtensions DisableDelayedExpansion
chcp 65001 >nul
cd /d "%~dp0" || exit /b 1
set "gitexe=git.exe"
for /d %%D in ("%LOCALAPPDATA%\GitHubDesktop\app-*") do if exist "%%D\resources\app\git\cmd\git.exe" set "gitexe=%%D\resources\app\git\cmd\git.exe"
set "old=1670e95770c0e24a839a87b3dd7a3a3adaaf4869"
set "scripts=Assets/_Game/Scripts"
set "backup=%TEMP%\GarageTales-%RANDOM%-%RANDOM%"
if not exist ".git" goto unavailable
if exist ".git\MERGE_HEAD" goto unavailable
"%gitexe%" symbolic-ref -q HEAD | findstr /x /l "refs/heads/garage-tales/rig-and-performance" >nul || goto unavailable
"%gitexe%" merge-base --is-ancestor %old% HEAD || goto unavailable
if not exist "Assets\_Game\Scripts\ItemNameLookup.cs" goto unavailable
if not exist "Assets\_Game\Scripts\Interaction\HandMotion.cs" goto unavailable
echo Проект "%CD%"
echo Закройте Unity. Будут обновлены только точные копии старых скриптов из первой версии Git.
echo Скрипты с другими правками останутся без изменений.
choice /C YN /M "Продолжить? Y - да, N - нет"
if errorlevel 2 exit /b
if not errorlevel 1 exit /b
call :check CameraRayManager.cs
call :check Interaction/HeldObjectController.cs
call :check Shop/ShopItemDefinition.cs
if exist "%backup%" echo Копии исходных файлов в "%backup%"
pause
exit /b

:check
set "file=%scripts%/%~1"
set "localfile=%file:/=\%"
if not exist "%localfile%" goto skip
"%gitexe%" diff --quiet --cached HEAD -- "%file%" || goto skip
"%gitexe%" diff --quiet HEAD -- "%file%" && (
    echo [OK] %~1
    exit /b
)
"%gitexe%" diff --quiet %old% -- "%file%" || goto skip
if not exist "%backup%" (
    mkdir "%backup%" || goto skip
)
copy /b "%localfile%" "%backup%\" >nul || goto skip
"%gitexe%" restore --worktree --source=HEAD -- "%file%" || goto skip
echo [Обновлено] %~1
exit /b

:skip
echo [Проверьте вручную] %~1
exit /b

:unavailable
echo Проверьте GitHub Desktop, папку проекта и завершите слияние в ветке garage-tales/rig-and-performance.
pause
exit /b 1
