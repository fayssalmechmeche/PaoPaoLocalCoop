# Opens local co-op directly with the in-development mod (without going through the menu of a first window).
# Window 1 starts the controller relay and window 2 by itself.
$g = 'C:\Program Files (x86)\Steam\steamapps\common\PaoPao'
Copy-Item "$PSScriptRoot\..\CoopLocal\bin\Release\net6.0\CoopLocal.dll" "$g\BepInEx\plugins"
$env:SteamAppId = '3024130' # started outside Steam
Start-Process "$g\PaoPao.exe" -WorkingDirectory $g -ArgumentList '--coop-local', '--coop-window', '1', '-popupwindow'
