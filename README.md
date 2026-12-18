# Graves

![Graves](media/thumbnail.jpg)

When you die, a gravestone with your name marks the spot and holds what you were carrying.

- Open the plot with **F** to take things back out
- Targeting computers list it, so you can find your way back
- Die aboard a ship and the grave goes on that ship's floor
- Write a note on it, or take it off the targeting computers
- Recycle the headstone to take everything at once

Every player needs this mod, and so does the server.

## Install

The easy way is [Stellar Mod Manager](https://github.com/jollyname/StellarModManager). By hand: install [MelonLoader](https://melonwiki.xyz/) for StellarDrive, then put `Graves.dll` from the [releases](https://github.com/3ndl3ssSkys/StellarDrive-Graves/releases) into the game's `Mods` folder.

Tested on StellarDrive Demo 0.8.3.

## Build it yourself

You need the [.NET SDK](https://dotnet.microsoft.com/download) (8 or newer) and the game with MelonLoader in it. The project uses the game's own DLLs from your copy, so none are included here.

1. Copy `GameDir.props.example` to `GameDir.props` and put your StellarDrive Demo folder in it.
2. Run `dotnet build -c Release`.

The DLL ends up in `bin/Release`.

## Credits

EndlessSkys

## Licence

MIT, see [LICENSE](LICENSE).
