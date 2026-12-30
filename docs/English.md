# SwitchPack Community

An offline Windows toolbox for troubleshooting Switch software and comparing packages for existing Atmosphère installations. The interface is in Simplified Chinese. This independent community project has no affiliation with Nintendo or the projects mentioned here.

**[Download RC6 for Windows x64](https://github.com/Ralsei1337/SwitchPack-Community/releases/download/v3.0.0-rc.6/SwitchPack-Community-3.0.0-rc.6-win-x64.zip)** · [Release notes and SHA-256](https://github.com/Ralsei1337/SwitchPack-Community/releases/tag/v3.0.0-rc.6) · [Report an issue](https://github.com/Ralsei1337/SwitchPack-Community/issues/new/choose)

Windows 10/11 x64 and .NET Framework 4.8 are required. This unsigned release candidate may trigger a SmartScreen warning. Verify the ZIP against the release checksum, extract it to a new folder on your PC, then run `SwitchPack.exe`. Try the error lookup without a card first. Card writes and console boot have yet to be verified on real hardware. Back up important data independently before testing on a spare card. The download contains no firmware, packages, keys, games or music.

- Bring your own trusted ZIP, 7Z (requires the Windows system `tar.exe` with 7Z support), or unpacked directory. A unique `atmosphere/package3` (PK31/FSS0) and `atmosphere/stratosphere.romfs` are required. Older formats, encrypted archives, split archives and custom installers are unsupported.
- **副本对比** selects an existing PC folder for read-only comparison. **保留优先** updates core files and fills missing applications/settings. **仅更新核心** updates only the recognized core. **暂停模块自启** parks recognized `boot2.flag` files, not every possible customization. **保留设置** controls category-level conflict handling. **查看明细** shows proposed changes. **电脑演练** verifies input data, not hardware compatibility. **开始换包** requires explicit confirmation and a typed drive letter.
- Only a mounted removable FAT32 or exFAT volume with an existing Switch environment can be written to. The app never runs a filesystem repair, clears the dirty flag, formats media, or installs to an arbitrary folder. Warnings block writes by default. **环境体检** or **换包工作台** can accept only `Dirty` and/or `Full Repair Needed` for the selected card after explicit consent and reinspection. Refresh, switching cards or disconnecting revokes consent. Writes still require confirmation. Write protection, unknown states and other failures cannot be dismissed. Stop if the device disconnects or has read errors. No network client, auto-update or telemetry. Imported applications are not executed on the computer.
- **主题工坊** controls motion, speed and lightweight mode. `F8` shows the WPF rendering tier and UI callback timing, not the display frame rate. [Embedded font license](Fonts.md).
- Protect important data independently. **备份到电脑** copies **previously exported** saves from known paths and optional applications/settings to an unencrypted, verified local ZIP. It cannot read system-internal saves. Do not share personal archives or logs. Firmware, boot entry configuration, protected game data, NAND, and emuMMC images are outside the deployment scope.
- **恢复上次** can reverse the last transaction, provided affected file hashes still match. **恢复中断** checks an interrupted transaction. A same-volume rollback directory is not an independent backup. Do not reboot the console or discard recovery files after a failed write.

## RC6 / AURA maintenance toolbox

RC6 fixes navigation markers and adds home framing, ambient lighting, interruptible transitions and a record-style player. The RC6 Windows release ZIP includes 30 character themes and the Chen Qianyu animation atlas. Extract the entire ZIP, including the themes directory.

Use **Ctrl+K** to find a tool, **Enter** to open the first match and **Esc** to dismiss the switcher. The startup page **维护中枢** links to the original package workbench (**换包工作台**) and other tools. In **游戏排障**, choose the symptom and recent change. Optionally import a UTF-8 Atmosphère crash report or explicitly scan a selected PC copy to match program IDs and observe add-on files. A game name is a label, not an ID lookup. Only the user can reproduce the problem on the console. Manual one-variable comparisons and a redacted text report are available. No games are run and nothing is repaired automatically.

**报错查询** searches a limited offline index by error code, keyword or Horizon Result, e.g. `0x4A8`. **文件校验** compares a local file with an expected SHA-256 digest. See the [maintenance guide](Maintenance.md) for limits and sources. Optional companion settings in `companion.dat` can include private text and an avatar. Local MP3/WAV playback uses Windows media components. No songs are bundled; the queue is session-only. Do not upload settings or crash logs.

## Theme studio and appearance

The source-only build includes a vector handheld illustration, six gradient palettes and custom wallpaper support. Press `F7` to toggle pointer parallax and contour drift for this session. Motion pauses during tasks and when the window loses focus. Lightweight mode reduces animation and blur. In the Windows release, choose Chen Qianyu in a split home layout and press `F6` for still or animated display. The `F6` toggle stays hidden without a matching theme and atlas.

**主题工坊** opens the offline theme studio. Import PNG/JPG to derive a palette, then drag, zoom, adjust brightness and saturation in **构图调色**. Pick a layout, glass strength and one of seven particle effects, or disable motion. **我的主题 → 收藏当前** saves up to 24 named presets. **保存主题** commits the active appearance and startup preference (fixed, random built-in or random favorite). AURA shares the DEPTH and MOTION+ profile and only reads older preferences if its own file is absent. Saving leaves both older files untouched.

Use **壁纸预览 → 1:1 像素** to view a loaded wallpaper at its decoded pixel size. Drag to pan. The app never downloads images.

`%LOCALAPPDATA%\SwitchPack\appearance-motion.dat`, older `appearance-v2.dat` and `appearance.dat` files, local presets under `Looks` and exported `.sptheme` files can contain the entire unencrypted re-encoded custom image, not just its visible crop. Do not share sensitive images. The third-party artwork in the release ZIP is not covered by the code’s MIT license. See `themes/CREDITS.md` and `themes/operators/CREDITS.md`. Source archives and exported built-in themes exclude the artwork.

## Package and backup tools

- **环境体检** checks a local copy or a recognized card and flags incomplete components. It is not a drive repair or boot test. **双包对比** compares two independent local packages by relative path and hash. Drop both files together, or pick each side. Select a changed, recognized UTF-8 settings file for a bounded line comparison. No deployment plan is created by the comparison.
- **插件排查** lists supported modules and boot flags, not running processes. **暂停所选自启** is a real, separately confirmed write on eligible cards. It parks just one flag and becomes the latest undo point. There is no multilevel undo.
- **备份中心** rechecks embedded SHA-256 inventories on new exports. Older archives without a manifest can be listed but are not verified. Selected verified entries can be saved to a new PC ZIP, never to a card. An embedded digest does not prove authenticity or game save usability.
- **操作记录** retains the last 100 task outcomes in memory. Preview an aggregate text report before saving it locally. Do not share screenshots containing paths, IDs or configuration text. See the [illustrated guide](Workbench.md).

## Build

Windows 10/11 x64, .NET Framework 4.8 desktop and the Framework C# compiler. Run `./build.ps1 all` from PowerShell, `./build.ps1 preview` to render simulated screenshots, or `./release.ps1` for tested portable and source ZIPs. The source is licensed under MIT. Files supplied by the user remain subject to their own licenses. See the [Chinese README](../README.md) and [security policy](../SECURITY.md).
