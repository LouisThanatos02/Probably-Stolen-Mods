# Probably Stolen mods

Source and Windows build scripts for two community mods. Game binaries, game assets and external libraries are excluded. The build uses the assemblies from your own installed copy of the game.

| Mod | Version | What it does |
| --- | --- | --- |
| [Turbo Booster Convenience](turbo-booster-convenience/) | 1.4.0 | Drag a turbo booster onto a machine window or click the window with a booster equipped. |
| [Interface Focus](wilde-ui-pin/) | 1.0.0 | Temporarily hide existing machine windows while using the upgrade or feedback interface. |

## Build

Use PowerShell on Windows with the .NET Framework C# compiler. From the repository root, run the script for the mod you want. If the game is installed in a custom folder, pass its location with -GameDir.

~~~powershell
.\turbo-booster-convenience\build.ps1
.\wilde-ui-pin\build.ps1 -GameDir 'D:\SteamLibrary\steamapps\common\Probably Stolen'
~~~

Each build writes to a release subfolder within its own mod directory. Use the matching manifest and DLL together. Check the mod's README for version details, behavior and development references. Compilation alone does not guarantee compatibility with a particular game patch.

## 繁體中文

此處分享「更便利的渦輪加速器」和「介面專注」的原始碼及建置方法。需要自行安裝遊戲。請在各模組的 release 資料夾選取對應版本的 DLL 及 manifest.xml。若曾編譯過其他版本，請避免同時載入新舊 DLL。功能、版本及開發參考請見各自的說明。
