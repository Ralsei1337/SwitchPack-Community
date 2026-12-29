# SwitchPack Community

A local, Windows x64 desktop package planner for existing Atmosphère installations. The current interface is in Simplified Chinese. **Release candidate, not verified on live hardware.** No firmware, third-party software, account data or keys are distributed. Independent community project; not affiliated with Nintendo or any project mentioned here.

- Bring your own trusted ZIP, 7Z (requires the Windows system `tar.exe` with 7Z support), or unpacked directory. A unique `atmosphere/package3` (PK31/FSS0) and `atmosphere/stratosphere.romfs` are required. Older formats, encrypted archives, split archives and custom installers are unsupported.
- **副本对比** selects an existing PC folder for read-only comparison. **保留优先** updates core files and fills missing applications/settings. **仅更新核心** updates only the recognized core. **暂停模块自启** parks recognized `boot2.flag` files, not every possible customization. **保留设置** controls category-level conflict handling. **查看明细** shows proposed changes. **电脑演练** verifies input data, not hardware compatibility. **开始换包** requires explicit confirmation and a typed drive letter.
- Only a mounted removable FAT32 or exFAT volume with an existing Switch environment can be written to. The app never runs a filesystem repair, clears the dirty flag, formats media, or installs to an arbitrary folder. Warnings and unknown health states prevent writes. No network client, auto-update or telemetry. Imported applications are not executed on the computer.
- Protect important data independently. **备份到电脑** copies **previously exported** saves from known paths and optional applications/settings to an unencrypted, verified local ZIP. It cannot read system-internal saves. Do not share personal archives or logs. Firmware, boot entry configuration, protected game data, NAND, and emuMMC images are outside the deployment scope.
- **恢复上次** can reverse the last transaction, provided affected file hashes still match. **恢复中断** checks an interrupted transaction. A same-volume rollback directory is not an independent backup. Do not reboot the console or discard recovery files after a failed write.

## Build

Windows 10/11 x64, .NET Framework 4.8 desktop and the Framework C# compiler. Run `./build.ps1 all` from PowerShell, `./build.ps1 preview` to render simulated screenshots, or `./release.ps1` for tested portable and source ZIPs. The source is licensed under MIT. Files supplied by the user remain subject to their own licenses. See the [Chinese README](../README.md) and [security policy](../SECURITY.md).
