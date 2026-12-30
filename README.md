<!-- markdownlint-disable MD033 MD013 MD041 -->
<h1 align="center">KyroBytes Lua Tools</h1>

<p align="center">
  Windows x64 desktop toolkit for compiling standard Lua source (5.1–5.4) and recovering source from compatible bytecode — completely local, fast, and free.
</p>

<p align="center">
  <a href="https://github.com/0x7aRby/KyroBytes-Lua-Tools/stargazers"><img src="https://img.shields.io/github/stars/0x7aRby/KyroBytes-Lua-Tools?style=social" alt="GitHub stars" /></a>
  <img src="https://img.shields.io/badge/version-1.1.0-55E6D2?labelColor=0D141D" alt="Version 1.1.0" />
  <img src="https://img.shields.io/badge/.NET-10.0-512BD4?labelColor=0D141D" alt=".NET 10.0" />
  <img src="https://img.shields.io/badge/Lua-5.1%20%7C%205.2%20%7C%205.3%20%7C%205.4-2C2D72?labelColor=0D141D" alt="Lua 5.1-5.4" />
  <img src="https://img.shields.io/badge/platform-Windows%2010%2F11%20x64-0078D4?labelColor=0D141D" alt="Windows 10/11 x64" />
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-34D399?labelColor=0D141D" alt="MIT License" /></a>
</p>
<!-- markdownlint-enable MD033 MD013 MD041 -->

Built with **WPF**, **Material Design in XAML**, and official **Lucide** SVG icons. All compilation and bytecode recovery run locally on your machine using bundled official Lua toolchains (`5.1.5`, `5.2.4`, `5.3.6`, `5.4.9`) and a pinned **unluac** component.

> [!NOTE]
> The application runs **free by default** with no login required. An optional **KeyAuth 1.2** licensing module is included and can be enabled via a local, gitignored config file (`keyauth.local.json`).

---

## Features at a Glance

| Area | Capabilities |
| :--- | :--- |
| **Compiler** | Compile `.lua` files or entire folders to `.luac` bytecode for Lua `5.1`, `5.2`, `5.3`, or `5.4`, or enable **Check syntax only** without writing bytecode. |
| **Decompiler** | Auto-detects standard Lua `5.1–5.4` bytecode headers from `.luac` / `.luc` files, recovers source with pinned `unluac`, and validates output before saving. |
| **Batch & Safety** | Drag-and-drop files/folders, ignores directory links, isolates each run in a unique session folder, prevents overwriting inputs/outputs, and supports live cancellation. |
| **Feedback & UX** | Per-file activity logs, animated Material Design UI honoring Windows reduced-motion settings, and native Windows notifications. |
| **Optional Auth** | Built-in **KeyAuth 1.2** integration (`Sign in` / `Register` with license key, HWID check, and background session heartbeat) — disabled by default. |

---

## Quick Start

### Run the portable release

Open `artifacts/KyroBytes-win-x64/XteamLuaTools.exe` and keep the full folder together (including `LuaTools`). The portable build is self-contained with .NET 10, all four Lua runtimes, `unluac`, and a minimal Java runtime — no separate .NET or Java installation is required.

> [!IMPORTANT]
> Requires **Windows 10/11 (64-bit)**. Startup verifies recovery tools locally; normal file processing never downloads dependencies.

### Output Locations

| Tool | Default Output Directory |
| :--- | :--- |
| **Compiler** | `Desktop/KyroBytesOutput/<session>` |
| **Decompiler** | `Desktop/KyroBytesDecompilerOutput/<session>` |

Duplicate filenames automatically receive suffixes so previous results are never overwritten. Use **Open output** in the app to jump straight to the latest session folder.

---

## Compiler & Decompiler Notes

### Compiler (`5.1.5` · `5.2.4` · `5.3.6` · `5.4.9`)

- User Lua scripts are **never executed** by the desktop application.
- **Debug information** preserves line numbers and local variable names (enabled by default to improve future source recovery). Disabling it strips debug symbols — it does **not** encrypt or obfuscate code.
- Target runtimes must match the bytecode version and ABI. Bundled compilers produce standard **Windows x64** chunks (32-bit Lua 5.1/5.2 targets may require a matching 32-bit compiler).
- Source files are limited to **32 MiB** each; syntax errors are reported per file without discarding successful files from the same batch.

### Decompiler (`unluac`)

- Recovers standard Lua `5.1–5.4` bytecode only. Original formatting and comments are not stored in bytecode.
- Bytecode inputs are limited to **64 MiB** each.
- **LuaJIT**, stripped/modified, custom, or encrypted bytecode formats are explicitly unsupported. Failures are reported honestly — hex dumps and placeholder source are never saved as successful recovery.

---

## Build & Verify

Install a supported **.NET 10 SDK**, then run from the repository root:

```powershell
# Build Release binary
dotnet build XteamLuaTools.csproj -c Release

# Run regression suites (compiler & decompiler)
dotnet run --project Tests/CompilerRegression/CompilerRegression.csproj -c Release
dotnet run --project Tests/DecompilerRegression/DecompilerRegression.csproj -c Release

# Smoke tests
dotnet build XteamLuaTools.csproj -c Release -p:OutputPath=bin/ProductionCheck
dotnet run --project Tests/DesktopSmoke/DesktopSmoke.csproj -c Release

# Build self-contained portable release + SHA256SUMS.txt
powershell -NoProfile -File Build/Publish-Portable.ps1
```

To rebuild the native Lua binaries from official, SHA-256-pinned sources using the x64 MSVC toolchain:

```powershell
powershell -NoProfile -File Build/Build-LuaTools.ps1
```

---

## Optional KeyAuth Licensing

By default, KyroBytes Lua Tools launches straight into the workspace with **no account or license key required**.

To enable **KeyAuth API 1.2** authentication (`Sign in` / `Register` with license key, HWID binding, and a 2-minute session heartbeat with grace retries):

1. Copy [`keyauth.example.json`](keyauth.example.json) to `keyauth.local.json` next to `XteamLuaTools.exe`.
2. Set `"enabled": true` and fill in your KeyAuth application credentials:

```json
{
  "enabled": true,
  "name": "YOUR_APP_NAME",
  "ownerId": "YOUR_OWNER_ID",
  "version": "1.0"
}
```

> [!TIP]
> `keyauth.local.json` is listed in `.gitignore`, so your application credentials are never committed to Git. KeyAuth API 1.2/1.3 does not require placing your `Application Secret` inside the client application.

---

## Repository Structure

| Path | Description |
| :--- | :--- |
| `Views/` | WPF windows and workspace pages (`MainWindow`, `StartupWindow`, `CompilerControl`, `DecompilerControl`, `DiscordControl`, optional `LoginWindow`). |
| `Handlers/` | Compilation, decompilation, process runner, output isolation, notifications, motion preferences, and `AuthSession` heartbeat. |
| `Models/` | Data models and optional KeyAuth client (`KeyAuth.cs`, `KeyAuthConfig.cs`). |
| `Controls/` / `Styles/` | Custom button content, dark Material Design theme, and animations. |
| `LuaTools/` | Bundled Lua `5.1–5.4` binaries, `unluac.jar`, manifests, and component licenses. (`java/` and `java21/` are excluded from Git.) |
| `Build/` | Portable publish script and SHA-256-pinned native Lua build script. |
| `Tests/` | Compiler regression, decompiler regression, dependency smoke, and desktop smoke suites. |
| `design-previews/mui/` | Separate React/MUI visual experiment (not part of the WPF desktop app or portable package). |

---

## Distribution & Security

- Local builds produced by `Build/Publish-Portable.ps1` are **unsigned**. Public distribution requires a publisher **code-signing certificate** and validation across your target Windows 10/11 device matrix.
- Bundled third-party components and licenses are documented inside [`LuaTools/`](LuaTools/). UI package licenses (`MaterialDesignThemes`, `SharpVectors`, `Lucide`) remain with their respective packages.
- Never commit `keyauth.local.json`, secrets, or Seller API keys into the repository.

---

## Links

- **Repository:** https://github.com/0x7aRby/KyroBytes-Lua-Tools
- **Releases:** https://github.com/0x7aRby/KyroBytes-Lua-Tools/releases
- **License:** [MIT](LICENSE)
- **Arabic status note:** [`ANALYSIS_REPORT_AR.md`](ANALYSIS_REPORT_AR.md)
