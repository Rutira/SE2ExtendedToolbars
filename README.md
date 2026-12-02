# SE2ExtendedToolbars

Current version: **1.0.1** (assembly/file version **1.0.1.0**).

Adds mouse-wheel navigation to Space Engineers 2 toolbars: cycle cells with the wheel, cycle block variants with Shift+wheel, and cycle toolbar pages with Ctrl+Shift+wheel.

The GUI options tab includes a toolbar page-count slider (default 20, range 9–30). The plugin stores this setting in `%APPDATA%\SpaceEngineers2\ExtendedToolbars\settings.json`; pages hidden by lowering the setting are retained.

## Before you run it

This is a prototype plugin, not part of the game. A plugin is code that runs inside Space
Engineers 2 with the same access to your PC as any program you start, and it is not signed or
checked by anyone. Only run it if you trust the person who gave you this zip, and back up any
save you care about first.

## Try it

1. Unzip anywhere.
2. Double-click `launch.cmd`. It finds Space Engineers 2 through Steam and starts it with the plugin.
   If it can't find Steam, run `.\find-game.ps1 -SteamDir "<folder containing steam.exe>"` once in PowerShell.
3. Enter a world and use the mouse wheel to cycle toolbar cells, Shift+mouse-wheel to cycle block variants (when supported by the selected block), or Ctrl+Shift+mouse-wheel to cycle pages. Add and edit tools on each page with the normal toolbar editor; selection and activation remain native.

Prefer starting from Steam? Add this to the game's Launch Options instead:
`-plugins:"C:\full\path\to\SE2ExtendedToolbars.dll"`

## Create a game shortcut that loads the plugin

1. Extract the release zip to a permanent folder. Keep `SE2ExtendedToolbars.dll` and `0Harmony.dll` together in that folder.
2. In your Steam library folder, find `SpaceEngineers2\Game2\SpaceEngineers2.exe`. The Steam library path can differ between PCs.
3. Right-click `SpaceEngineers2.exe` and choose **Show more options** (if shown) > **Send to** > **Desktop (create shortcut)**.
4. Right-click the new shortcut, choose **Properties**, and edit **Target**. Keep the executable path in quotes, then append a space and the plugin argument. For example:

   `"C:\SteamLibrary\steamapps\common\SpaceEngineers2\Game2\SpaceEngineers2.exe" -plugins:"C:\Games\SE2ExtendedToolbars\SE2ExtendedToolbars.dll"`

   Replace both example paths with the actual game executable and the extracted plugin DLL locations. Do not put the `-plugins` argument in **Start in**.
5. Optionally set **Start in** to the game's `Game2` folder, click **Apply**, then **OK**. Start Steam and use the shortcut to launch the game with the plugin.

## What it does

- Cycles to the next/previous enabled toolbar page (10 slots each), wrapping at the first/last enabled page without changing saved toolbar contents.
- Cycles toolbar cells with the unmodified mouse wheel, wrapping within the current page rather than changing a block variant or falling through at a variant boundary.
- Uses the game's looping adjacent-variant action with Shift+mouse-wheel; Shift+wheel does not change toolbar cells.
- Suppresses native adjacent-toolbar, adjacent-tile and adjacent-variant actions while Ctrl+Shift+mouse-wheel is held, so the chord only changes pages.

## Keys

- Mouse-wheel up/down: previous/next toolbar cell, wrapping within the current page.
- Shift+mouse-wheel up/down: cycle the selected block's variants in a loop, when supported.
- Ctrl+Shift+mouse-wheel up/down: next/previous toolbar page.
- Ctrl+Alt+mouse-wheel is also available for pages when it does not conflict with another default game binding.

These are the default bindings shown in the game's Controls settings for the toolbar actions. If you customize an action there, the plugin routes the wheel behavior through that action's active binding; the old Ctrl+Shift variant override is migrated to Shift+wheel to avoid colliding with page navigation.

## Known limits

- Prototype: single player only unless stated otherwise.
- Built against Space Engineers 2 4.0.0.3169 (Steam). A game update can break it.

## Logs

- Plugin: `%APPDATA%\SpaceEngineers2\ExtendedToolbars\`
- Game: `%APPDATA%\SpaceEngineers2\Temp\Logs\` (search for "Plugin NOT loaded" if nothing happens)

## Third-party

Uses [Harmony](https://github.com/pardeike/Harmony) (`0Harmony.dll`), MIT licence - see
`0Harmony-LICENSE.txt`.

## Build from source

`run-game.ps1` builds, deploys a copy to `bin\Deploy` and launches the game.
`package.ps1` makes the shareable zip in `dist\`.
