@echo off
cd /d "%~dp0"
echo Compilando Home Inventory Desktop...
dotnet build "HomeInventory.sln" --nologo
if errorlevel 1 (
    echo.
    echo ERROR: la compilacion fallo. Revisa el mensaje anterior.
    pause
    exit /b 1
)

set "DESKTOP_EXE=src\HomeInventory.Desktop\bin\Debug\net10.0-windows\HomeInventory.Desktop.exe"
if not exist "%DESKTOP_EXE%" (
    echo.
    echo ERROR: no se encontro el ejecutable generado:
    echo %DESKTOP_EXE%
    pause
    exit /b 1
)

start "" "%DESKTOP_EXE%"
