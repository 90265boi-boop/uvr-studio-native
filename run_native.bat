@echo off
cd /d "%~dp0"
if exist "%~dp0UVR Studio.exe" (
    start "" "%~dp0UVR Studio.exe"
) else if exist "%~dp0native\publish\UvrNative.App.exe" (
    start "" "%~dp0native\publish\UvrNative.App.exe"
) else if exist "%~dp0native\UvrNative.App\bin\Release\net10.0-windows\UvrNative.App.exe" (
    start "" "%~dp0native\UvrNative.App\bin\Release\net10.0-windows\UvrNative.App.exe"
) else (
    dotnet run --project native\UvrNative.App -c Release
)
