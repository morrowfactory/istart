[English](MACOS.md) | [简体中文](zh-CN/MACOS.md)

# iStart for Mac

The native SwiftUI and AppKit preview targets macOS 13 or later. One universal app supports Apple silicon and Intel. Windows builds have a separate release cycle.

## Installation and controls

1. [Download iStart for Mac 0.1.0-preview.1](https://github.com/morrowfactory/istart/releases/download/mac-v0.1.0-preview.1/iStart-Mac-0.1.0-preview.1-universal.dmg). The [Mac release page](https://github.com/morrowfactory/istart/releases/tag/mac-v0.1.0-preview.1) includes the checksum and `mac-release-manifest.json`. Download the checksum alongside the DMG to verify with `shasum -a 256 -c iStart-Mac-*.dmg.sha256`.
2. Open the DMG, drag **iStart** to Applications, eject the image and launch the installed app. This preview has an ad hoc signature. It lacks Developer ID signing and Apple notarization. macOS may warn on first launch. Verify the source and consult [Apple’s guide](https://support.apple.com/guide/mac-help/mh40616/mac). Keep system security protections enabled.
3. Click the blue menu bar icon or press **Option-Space**. If busy, iStart tries **Control-Option-Space**. The footer shows the active shortcut. Esc clears a search or dismisses the panel. The footer power icon and Command-Q quit iStart.
4. Command-1 through Command-5 change views. Command-F focuses search. Use the arrow keys to select and Return to open. Click Add or drop items from Finder. Right-click to reveal, save, remove or hide. Removing or hiding a shortcut leaves its target intact.
5. Command-comma opens settings for top or side navigation, language, login and activity sources. The scissors open Screenshot. Shift-Command-5 also works. The Windows annotation editor, Start integration and automatic updater are outside this preview. Quit and replace the app to update it.

## Local data

- Application discovery checks system and personal Applications directories and one level of subfolders. Frequent shows running, recorded and saved apps. Choose All to browse. Search checks names, paths and bundle identifiers before limiting matches to 30. Counting foreground switches while iStart runs is enabled by default and can be turned off.
- Recent Files shows up to 100 files added or opened in iStart. Optional Spotlight results use the last 30 days in Desktop, Downloads and Documents. Parent folders also inform folder ordering. Indexing and access restrictions can limit results.
- Manually saved websites keep the full address. Optional Chrome and Edge history reads up to 1,000 rows per default profile, groups by host and shows up to 30 site roots. It does not read cookies, passwords or private windows.
- Both external history options start off. Results stay in memory. Opening items with iStart creates local activity. A refresh runs at startup, on reopen after five minutes or with Command-R.
- Configuration and activity use `~/Library/Application Support/iStart/library.json` and one backup. Clearing iStart activity keeps saved shortcuts, original files and external history. Activity stays on the Mac. Quit and move the app to Trash to uninstall. Personal settings remain.

## Build and checks

With Xcode installed on a Mac, run `bash scripts/Build-Mac.sh` and `bash scripts/Test-Mac.sh` from the repository root. Output goes to `artifacts/macos/`. CI checks the same disk image on both architectures, including its source revision, signature, startup and window rendering with an isolated library. Artifacts expire after seven days. Real shortcut conflicts, login behavior, privacy prompts, external displays and compatibility across macOS releases still require interactive checks.
