Canyon Windswept (PC / Steam only)

1. Install BepInEx 5 (x64) into the Gorilla Tag folder and run the game once.
2. Install the .NET SDK (8 or newer) from Microsoft.
3. Unzip this folder, then run build.bat.
4. Copy bin\Release\netstandard2.1\CanyonWindswept.dll to Gorilla Tag\BepInEx\plugins.

Press F5 (with the game window focused) to show or hide the menu.

Settings appear after the first run in BepInEx\config\com.community.canyonwindswept.cfg

Troubleshooting (see BepInEx\LogOutput.log)
- Mod loads but never runs: set HideManagerGameObject = true in BepInEx\config\BepInEx.cfg
- "No Canyon Cookoff speakers matched": the log lists the Canyons audio sources.
  Set ClipNameKeyword to part of the right clip name.
- No Canyons lines at all: send the log to whoever is editing the code.

Fan-made, not endorsed by Another Axiom. Use at your own risk.
