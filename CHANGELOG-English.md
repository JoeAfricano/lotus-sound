# Changelog

Format: [Keep a Changelog](https://keepachangelog.com/en/1.1.0/). Versions: [SemVer](https://semver.org/).

## [0.9.3-beta] — 2026-12-25

### Changed
- **Settings reorganized** in four parts: General (tray, hotkey, confirmation sound, start with Windows, output lock, language), Automation, Updates, and Restore and history. "See what is new" opens the Updates part directly.

## [0.9.2-beta] — 2026-12-25

### Added
- **Lotus Sound sound engine** (Experimental): the equalizer now has its own engine, built from scratch. It runs after the driver's effects (removing none), applies up to 16 bands, preamp, balance, mono and channel swap, and really shows that sound goes through the equalizer. Install and remove from the screen, with confirmation; removing puts every value back. Equalizer APO users can keep it.
- **One installer**: installs the app and the sound engine together (the engine asks for administrator once, only for that step). Uninstalling takes the engine off every output.
- **Channel tweaks** in the Equalizer: balance, mono sound and left/right swap.
- **My sounds** on Home: named sounds with a cover (ready covers or your own picture) that switch the output and the equalizer together, in one tap.
- **Test area** in the Equalizer: footsteps, gunfire, voices, rain and music to hear presets before applying them.
- Themed backgrounds on every tab and presets with art.

### Changed
- **Updates like in Lotus**: checks when it opens and every 12 hours while open, a dot on Settings, a bar with "Update now" and "See what is new", release notes in Settings. "Install by itself" warns 20 seconds before, can be postponed and never installs during a full-screen game.
- Hub-style Home: "Now playing" with the current output, output picker and connection summary; the mission joined My sounds.
- Smaller install (only the files the app uses).

### Fixed
- The installer said .NET 10 was missing even when it was installed.
- Repeated administrator prompts on updates with no engine change.

## [0.9.1-beta] — 2026-12-24

First version published on GitHub.

### Added
- **Automatic updates**: when it opens, Lotus Sound looks for a new version (at most once every 20 hours) and offers "Update now". Optional "Install by itself" (off by default). The installer runs only if its SHA-256 matches the published one.
- Health: real disconnections counted from Windows events.
- **Play on** in Home: every active output (speakers, headphones, USB, Bluetooth, HDMI) in one tap, not only rear-panel speakers and headphones.
- The Home mission adapts to your PC: with speakers and headphones on separate devices the switch is already ready; USB or Bluetooth headset users can skip it.
- **How it works** in Help: a short tour of every tab.
- 6 new equalizer presets: Strong footsteps (Battle royale), Adventure (open world), Racing, Music, Less hiss (bright headset) and Small speakers.

### Changed
- **New look**: flat dark surfaces, a single pink for actions and selection, same corners and widths on every screen, cleaner tabs. Home shows the current output and the mission side by side.
- Health: the technical data of each check sits behind an info icon (and in the report) instead of raw text.
- The Realtek Audio Console switch runs without showing the console window.

### Fixed
- Connections could stop following Windows changes when opened from Home.
- An output switch that hung in Windows stayed "pending" in the history; it is now a failure.
- Tooltips (Mute, Group, Remove) are translated too.
- Updates: the `.sha256` must carry the installer's own name; longer time allowed to download the installer.

## [0.9.0-beta] — 2026-12-20

First version with every part of v1.

### Added
- **Home** with summary, "set up your sound" mission and one-click Speakers | Headphones switch.
- **Connections**: jacks in the driver's colors, drag Speakers/Headphones/Headset, Undo.
- **Speakers ⇄ headphones switch** on the rear panel through Realtek Audio Console, learned by itself and checked through the jacks (Experimental).
- **Tray mode**, selectable hotkey, **default output lock** (off by default) and **start with Windows**.
- **Mixer**: per-program and per-group volume and mute, ChatMix with original volumes kept.
- **Equalizer** through Equalizer APO: curve, presets, AutoEq import, export and import, level-matched A/B, undo (Experimental).
- **Automation**: rules and Play/Work/Movie profiles, off by default, with repeat protection (Experimental).
- **Health**: 9 evidence-based checks, 0–100 score, missions, achievements, "Where did the sound come from?" and blind A/B games, HTML and JSON report (Experimental).
- **Drivers**: step by step with official links and safety tips.
- **Settings**: language, history of changes, **Restore everything** and GitHub updates with SHA-256 check.
- Per-user installer, no administrator, with `.sha256` file.
