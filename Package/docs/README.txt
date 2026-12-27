=====================================================================
LOCAL CO-OP FOR PAO PAO  (unofficial mod)  -  version 0.4.0
=====================================================================

Play with two players on the SAME PC using two gamepads: the screen is split in two
(one game window on the left, one on the right), or one screen per player if you have two.

REQUIREMENTS
  - PAO PAO (full game) installed in Steam.
  - Windows 10 or 11 (64-bit).
  - Two Xbox-compatible gamepads (XInput), plugged in BEFORE starting.
  - Nothing else to install: everything is in the zip.

INSTALL
  1. Game folder: in Steam, right-click PAO PAO > Manage > Browse local files.
  2. Extract the WHOLE zip into that folder. winhttp.dll must end up next to PaoPao.exe.
     With Windows' "Extract all", remove "PaoPaoLocalCoop_v0.4.0" from the end of the suggested path:
     otherwise the files go into a subfolder and the mod does not load.
     (If you already use BepInEx 6 in this game, only take BepInEx\plugins\CoopLocal.dll.)
  3. Start the game from Steam. The FIRST start takes 1 to 3 minutes, with no window or a black one:
     the mod loader prepares its files. The next ones are normal.

UPDATING FROM 0.3.x
  Same steps, and accept to replace the files. Then delete the old
  PaoPaoLocalCoop.exe and its mod_files folder. Do not use the old program anymore: it would put the old version back.

PLAY
  1. Start PAO PAO from Steam as usual, then choose LOCAL CO-OP > PLAY in the main menu.
     The game closes and reopens as two windows.
  2. In one window: LOCAL CO-OP > HOST, then pick a world (or "+" for a new world), like in solo.
  3. In the other window: LOCAL CO-OP > JOIN. Order doesn't matter: "Join" waits until the game
     is open, then enters by itself (Cancel button to stop).
  Solo and the normal (online) CO-OP button are unchanged.

OPTIONS  (LOCAL CO-OP > OPTIONS, before you press PLAY)
  - Display: split screen, one screen each, or ask every time (with two screens or more).
  - Screen, or Player 1 / Player 2: which screen to use. "Identify screens" shows each screen's number.
  - Taskbar in game: visible, or hidden while the game is in front.
  - Auto start: skip the menus; the left window loads the last world played and the right one joins it.
  If a chosen screen is no longer connected, the game tells you before starting.
  The same settings are in BepInEx\config\local.paopao.cooplocal.cfg.

CONTROLS
  - Each player uses their own gamepad. First gamepad plugged in = left window,
    second = right window (whoever hosts).
    With ONE gamepad only: it controls the right window; the left window uses keyboard/mouse.
  - If a gamepad disconnects while playing (battery, idle), the other player is not affected. Turn it on again and
    press a button: it goes back to the same player. If BOTH are off and you do not use Steam Input
    (Xbox gamepads), turn on the left player's gamepad first.
  - With Steam Input (PlayStation, Switch gamepads...), each player keeps their own gamepad even if Steam changes
    the order. So "Reorder controllers" in Steam has no effect while playing: to exchange the gamepads, close both
    windows, change the order and start again.
  - Tool wheel: hold LB, aim with the RIGHT STICK, release LB.
  - The left window also accepts keyboard and mouse while it is in front.

SAVES
  The world belongs to the host: it is the same file as in solo.
  The host plays their solo character: same items, money, quests and house, in solo and in co-op.
  The joining player is stored inside that world (as "Player 2") and finds their character again each time.
  Up to 0.3.2, the host played a separate character in co-op. If a world has such a character, 0.4.0 makes it
  your character when you host that world. If the world also has a solo character, the game asks which one to
  play; the other one stays in the file. The original world is first copied to
  %LOCALAPPDATA%\PaoPaoLocalCoop\backups
  Back up your saves before trying (folder  %USERPROFILE%\AppData\LocalLow\ArtDock\PaoPao).

TROUBLESHOOTING
  - No LOCAL CO-OP entry in the main menu: check that winhttp.dll and the BepInEx and dotnet folders are
    next to PaoPao.exe.
  - A third "PaoPao" process without a window is normal: it reads the gamepads for both windows
    (Windows only gives gamepad input to the window in front). It stops when both windows are closed.
  - The taskbar stays hidden after a crash: start the game once, it comes back.
  - Logs: BepInEx\LogOutput.log, LogOutput.1.log... and %LOCALAPPDATA%\PaoPaoLocalCoop\logs
  - A game update can break the mod: it relies on an internal test tool from the developers.
    It may stop working at any time.

UNINSTALL
  Delete winhttp.dll, doorstop_config.ini, .doorstop_version, and the BepInEx and dotnet folders from the
  game folder. If you use other BepInEx mods, only delete BepInEx\plugins\CoopLocal.dll.
  Your saves are not touched.

IMPORTANT
  Unofficial fan mod, not affiliated with the developers (ArtDock). Use at your own risk.
  No game file is modified. This package contains no game file.
  See PaoPaoLocalCoop_LICENSES.txt for the components used (BepInEx, etc.).
  Play with the game you bought. This mod is not a way to play without owning the game.
  Source code: https://github.com/fayssalmechmeche/PaoPaoLocalCoop
