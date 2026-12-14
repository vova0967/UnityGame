@echo off
setlocal
chcp 65001 >nul
set "data=%~dp0Assets\_Game\Terrain\Data"
set "errors=0"
echo Проверка размеров TerrainData по аудиту от 14.12.2026
echo Папка "%data%"
echo.
call :check "New Terrain.asset" 3727772
call :check "New Terrain 1.asset" 19958644
call :check "TerrainData_8403e7cf-7312-496a-b7a3-7e4661637c3e.asset" 3584648
call :check "Forest Demo  Scene HD RP.asset" 6203660
call :check "Terrain Forest Demo Standard Source.asset" 6323916
call :check "Terrain Forest Demo Standard Source 1.asset" 5125184
call :check "Terrain_AssetPresentation.asset" 4133160
call :check "Terrain_ForestSample.asset" 3841904
echo.
echo Число предупреждений %errors%
echo Размеры могут отличаться после правки рельефа. Совпадение не гарантирует целостности.
echo Эта проверка ничего не меняет.
if /i not "%~1"=="--no-pause" pause
exit /b %errors%

:check
if not exist "%data%\%~1.meta" (
    echo [Нет метаданных] %~1.meta
    set /a errors+=1 >nul
)
if not exist "%data%\%~1" (
    echo [Нет файла] %~1
    set /a errors+=1 >nul
    exit /b
)
for %%F in ("%data%\%~1") do (
    if "%%~zF"=="%~2" (
        echo [OK] %~1
    ) else (
        echo [Сверить] %~1   сейчас %%~zF байт, в аудите %~2
        set /a errors+=1 >nul
    )
)
exit /b
