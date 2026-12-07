# A Plague Tale: Innocence — Arabic Localization Installer (Source Code v2.6.0.0)

This repository contains the **unmodified C# Windows Forms source code** (`v2.6.0.0`) for `A_Plague_Tale_Arabic_Installer.exe`, prepared for security inspection and reproducible builds (Nexus Mods review).

## 1. Overview & Security Transparency
- **Language & UI Framework:** C# / Windows Forms (`.NET Framework 4.x`)
- **Third-Party Libraries / NuGet Dependencies:** **None** (100% standard .NET Framework Base Class Library).
- **Assembly References:**
  - `System.dll` (`System.Diagnostics.Process`, `System.IO`, `System.Security.Cryptography.SHA256`)
  - `System.Drawing.dll` (`System.Drawing`, `System.Drawing.Drawing2D`)
  - `System.Windows.Forms.dll` (`System.Windows.Forms`)
  - Standard Win32 P/Invoke (`user32.dll`): `SetProcessDpiAwarenessContext` and `GetDpiForWindow` for Per-Monitor DPI Awareness V2.
- **Network / Telemetry:** **None.** The installer works 100% offline. The only external actions are user-initiated button clicks (`@FPS.07` TikTok and `creators.sa/esma3il` support link) which call `Process.Start` with `UseShellExecute = true`.
- **Backup & Integrity Safety:**
  - Verifies embedded payload checksums against `SHA256SUMS.txt` before touching any game file.
  - Refuses to run if `APlagueTaleInnocence_x64.exe` is running.
  - Backs up original game files into `<GameDir>\_ArabicPatchBackup\` (`All.psc`, `FONT\ENGLISH.DPC`, `TRTEXT\tt01.pc`, `BACKUP_SHA256.txt`) and never overwrites or deletes existing backups.
  - Verifies destination `SHA-256` after both install and restore (with automatic rollback on mismatch).

## 2. Build Requirements
- **OS:** Windows 10 or Windows 11 (x64)
- **Compiler / Runtime (either option works):**
  - **Option A (Built-in Windows .NET Framework 4.x compiler — no IDE required):**
    `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`
  - **Option B (IDE / CLI):**
    Visual Studio 2019/2022 or .NET SDK (`dotnet build`) targeting `net48` (`.NET Framework 4.8`).

## 3. Excluded Assets & Local Resource Setup
To respect copyright and keep the public source package clean, **game/localization files and third-party brand artwork are excluded** from this source package:

1. **Required Localization Payload (for a functional runtime installer):**
   Place the 4 files from the localization release package into `Payload\`:
   - `Payload\All.psc`
   - `Payload\FONT\ENGLISH.DPC`
   - `Payload\TRTEXT\tt01.pc`
   - `Payload\SHA256SUMS.txt`

2. **Optional External Branding Assets (for a 1:1 visual reproduction of v2.6.0.0):**
   Place into `LocalAssets\`:
   - `LocalAssets\header_art.png`
   - `LocalAssets\installer_icon.ico`
   - `LocalAssets\tiktok_icon.png`
   *(Note: `Assets\donate_icon.png` is custom-created and included directly in this source package. If `LocalAssets\` files are omitted, the code still compiles cleanly for inspection.)*

## 4. How to Build the EXE from Source

### Method A: Direct Build with `csc.exe` (Matches Original Release Build)
1. Optionally populate `Payload\` and `LocalAssets\` as described above.
2. Open **Command Prompt** in this folder and run:
   ```bat
   build_with_csc.bat
   ```
3. Output binary:
   `build\A_Plague_Tale_Arabic_Installer.exe`

#### Exact Original `csc.exe` Release Command
```bat
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /target:winexe /optimize+ /utf8output ^
    /win32icon:"LocalAssets\installer_icon.ico" ^
    /win32manifest:"src\app.manifest" ^
    /reference:System.dll,System.Drawing.dll,System.Windows.Forms.dll ^
    /resource:"LocalAssets\header_art.png",header_art.png ^
    /resource:"LocalAssets\tiktok_icon.png",tiktok_icon.png ^
    /resource:"Assets\donate_icon.png",donate_icon.png ^
    /resource:"Payload\All.psc",All.psc ^
    /resource:"Payload\FONT\ENGLISH.DPC",ENGLISH.DPC ^
    /resource:"Payload\TRTEXT\tt01.pc",tt01.pc ^
    /resource:"Payload\SHA256SUMS.txt",SHA256SUMS.txt ^
    /out:"build\A_Plague_Tale_Arabic_Installer.exe" ^
    "src\AssemblyInfo.cs" "src\Program.cs" "src\InstallerEngine.cs" "src\MainForm.cs"
```

### Method B: Visual Studio / `dotnet build`
1. Open `A_Plague_Tale_Arabic_Installer.sln` in Visual Studio and build in `Release` mode, **or** run:
   ```bat
   dotnet build A_Plague_Tale_Arabic_Installer.sln -c Release
   ```

## 5. Source File Inventory
- `src\AssemblyInfo.cs` — Assembly metadata & version (`2.6.0.0`)
- `src\Program.cs` — Application entry point, CLI flags (`--dir`, `--auto-install`, `--auto-restore`), Per-Monitor DPI V2 initialization
- `src\InstallerEngine.cs` — Game folder validation, `SHA-256` verification, backup, install, and restore engine
- `src\MainForm.cs` — Dark Theme RTL UI (`MainForm`, `AboutForm`, `TermsForm`, `DpiScaler`, custom rounded controls)
- `src\app.manifest` — `asInvoker` UAC & `PerMonitorV2` DPI manifest
