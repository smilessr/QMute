# QMute (Quick Mute)

A tiny Windows tray app that mutes your microphone with a single key, or allows push to talk functions.

It is one C# file, about 20 KB compiled, with no dependencies, installer, or 3rd party API.

## Features

- **Global hotkey toggle.** Bind any key, alone or with modifiers, to mute and unmute.
- **Push to talk.** Stay muted by default and hold a key to talk. This replaces the toggle if enabled.
- **Bound keys work normally in other apps.**
- **Follows the default input device** even if changed.
- **Convenient tray icon.** Green = unmuted, red = muted. Left click the icon to toggle, right click to open the menu.
- **Start with Windows** function, can also launch minimized to the tray at boot up.
- **Optional beeping noise** when toggling mute or pressing push to talk.
- **Closing the window** asks whether to minimize to the tray or exit completely.

## Download

Grab `QMute.exe` from the [releases page](../../releases) and run.

## Usage

1. Run `QMute.exe`. A small window opens.
2. Click the toggle button and bind the key you want to use. Modifier keys (e.g. Left Ctrl) can be bound. `Esc` cancels, so `Esc` cannot be bound.
3. Optional: tick push to talk and bind a button. It unmutes while you hold the button down, and releasing it mutes again.
4. Optional: tick start with Windows (minimized).

Minimizing the window sends it to the tray. Settings are stored in the registry under `HKEY_CURRENT_USER\Software\QMute`.

## Build from source

You only need Windows. Put `QMute.cs` and `build.bat` in the same folder and run `build.bat`. It uses the C# compiler that ships with Windows, so there is nothing extra to install.

## Notes

- QMute detects keys with a low-level keyboard hook. It only compares keypresses against your two bound keys and does not log or store anything. Some antivirus tools are wary of any program that uses keyboard hooks, so building from source is an option if yours complains.
- Windows does not let a normal program see keys typed into an app running as administrator. If you want the hotkey to work in an elevated app or game, run QMute as administrator too.
- QMute controls the default input device, not the separate "Default Communication Device". These are the same unless you set two different mics in Sound settings.

## License

MIT. See [LICENSE](LICENSE).
