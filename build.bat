@echo off
cd /d "%~dp0"
rem If the game is elsewhere, add: -p:GamePath="D:\path\to\Gorilla Tag"
dotnet build -c Release %*
if errorlevel 1 goto end
echo.
echo Done. Copy bin\Release\netstandard2.1\CanyonWindswept.dll into Gorilla Tag\BepInEx\plugins
:end
pause
