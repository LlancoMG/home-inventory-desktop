@echo off
cd /d "%~dp0"

rem Si la app ya esta abierta, sus DLL bloquean la copia durante la compilacion.
tasklist /FI "IMAGENAME eq HomeInventory.Desktop.exe" | find /I "HomeInventory.Desktop.exe" >nul
if not errorlevel 1 (
    echo Cerrando la instancia abierta de Home Inventory Desktop...
    taskkill /IM "HomeInventory.Desktop.exe" >nul 2>&1
    ping -n 3 127.0.0.1 >nul
    tasklist /FI "IMAGENAME eq HomeInventory.Desktop.exe" | find /I "HomeInventory.Desktop.exe" >nul
    if not errorlevel 1 (
        taskkill /F /IM "HomeInventory.Desktop.exe" >nul 2>&1
        ping -n 2 127.0.0.1 >nul
    )
)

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
