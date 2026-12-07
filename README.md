QMute
A tiny Windows tray app that mutes your microphone with a single key.
QMute flips the mute switch on your current default input device, the same one as Sound settings > Recording > Properties > Levels, so it works in every app at once. It is one C# file, about 20 KB compiled, with no dependencies and no installer.
Features
Global hotkey toggle. Bind any key, alone or with modifiers, to mute and unmute.
Push to talk. Stay muted by default and hold a key to talk. This replaces the toggle while it is enabled.
Keys keep working. Bound keys are not swallowed, so they still type normally in other apps.
Follows your default mic. Switch your default input device and QMute follows it.
Tray icon. Green means unmuted, red means muted. Left-click the icon to toggle, right-click for the menu.
Start with Windows. Optionally launches minimized to the tray at login.
Optional beep. A low tone for mute and a high tone for unmute.
Close options. Closing the window asks whether to minimize to the tray or exit completely.
Download
Grab `QMute.exe` from the Releases page and run it. No install needed.
Usage
Run `QMute.exe`. A small window opens.
Click the Toggle button and press the key you want to use. Modifier keys such as Left Ctrl can be bound on their own: press and release them. `Esc` cancels.
Optional: tick Push to talk, then click the Talk button and pick a key. Hold it to unmute, release to mute again.
Optional: tick Start with Windows (minimized).
Minimizing the window sends it to the tray. Settings are stored in the registry under `HKEY\\\_CURRENT\\\_USER\\\\Software\\\\QMute`.
Build from source
You only need Windows. Put `QMute.cs` and `build.bat` in the same folder and run `build.bat`. It uses the C# compiler that ships with Windows, so there is nothing to install.
Notes
QMute detects keys with a low-level keyboard hook. It only compares keypresses against your two bound keys and does not log or store anything. Some antivirus tools are wary of any program that uses keyboard hooks, so building from source is an option if yours complains.
Windows does not let a normal program see keys typed into an app running as administrator. If you want the hotkey to work in an elevated app or game, run QMute as administrator too.
QMute controls the default input device, not the separate "Default Communication Device". These are the same unless you set two different mics in Sound settings.
License
MIT. See LICENSE.
