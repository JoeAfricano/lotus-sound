# Changelog

Format: [Keep a Changelog](https://keepachangelog.com/en/1.1.0/). Versions: [SemVer](https://semver.org/).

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
