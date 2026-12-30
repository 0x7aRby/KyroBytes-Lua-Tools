# KyroBytes Lua Tools 1.1

Windows x64 desktop tools for compiling standard Lua source and recovering source from compatible bytecode. The desktop application uses WPF, Material Design in XAML, and official Lucide SVG icons. All file processing runs locally.

## Run the portable release

Open `artifacts/KyroBytes-win-x64/XteamLuaTools.exe`. Keep the complete folder together, including `LuaTools`. The release includes .NET 10, four Lua runtimes, unluac, and a minimal Java runtime; a separate Java or .NET installation is unnecessary. Startup checks recovery tools locally; normal processing never downloads dependencies. Windows 10/11 x64 is required.

## Compiler

- Select `.lua` files, choose a folder, or drop files/folders. Folder selection includes subfolders and ignores directory links.
- Select Lua 5.1, 5.2, 5.3, or 5.4. Bundled official versions are 5.1.5, 5.2.4, 5.3.6, and 5.4.9.
- Compile real `.luac` bytecode, or enable **Check syntax only** to parse source without writing bytecode. User programs are never executed by the desktop application.
- **Debug information** keeps line numbers and local names. It defaults on to improve subsequent source recovery. Disabling it strips debug symbols; it does not encrypt or securely protect code.
- Target runtimes must match the bytecode version and ABI. The bundled compilers produce standard Windows x64 chunks. In particular, 32-bit Lua 5.1/5.2 applications may require a matching compiler.
- Source files are limited to 32 MiB each. Syntax errors are reported per file and do not discard successful files from the same batch.

## Decompiler

Select `.luac` or `.luc` files containing standard Lua 5.1–5.4 bytecode. The version is detected from its header. Recovery uses the bundled, pinned unluac component and validates the result before saving.

Recovered source reconstructs the program; original formatting and comments are not stored in bytecode. Debug names can be preserved only when present. Stripped, modified, incompatible, or complex chunks can fail recovery. LuaJIT and custom/encrypted bytecode formats are explicitly unsupported. A failure is reported as a failure; hex dumps and placeholder source are never presented as successful recovery. Test recovered code before using it. Bytecode inputs are limited to 64 MiB each.

## Results and cancellation

Compiler output is under `Desktop/KyroBytesOutput`; recovery output is under `Desktop/KyroBytesDecompilerOutput`. Each batch creates a unique session folder. Duplicate filenames receive suffixes; existing outputs and inputs are not overwritten. **Open output** opens the latest session. Cancel stops the current tool process and preserves files that already completed. Closing the application also cancels processing.

Activity logs report actual per-file outcomes. Button labels and official icons confirm completed actions with rolling transitions and honor Windows reduced-motion preferences. Notifications use the Windows notification API; Windows controls banner display and notification permissions.

## Build and verify

Install a supported .NET 10 SDK, then run from the project directory:

```powershell
dotnet build XteamLuaTools.csproj -c Release
dotnet run --project Tests/CompilerRegression/CompilerRegression.csproj -c Release
dotnet run --project Tests/DecompilerRegression/DecompilerRegression.csproj -c Release
dotnet build XteamLuaTools.csproj -c Release -p:OutputPath=bin/ProductionCheck
dotnet run --project Tests/DesktopSmoke/DesktopSmoke.csproj -c Release
powershell -NoProfile -File Build/Publish-Portable.ps1
```

`Build/Publish-Portable.ps1` builds a self-contained Windows x64 package and generates `SHA256SUMS.txt`. Publish output is local and unsigned. Public distribution still needs the publisher's signing certificate and testing on the intended Windows/device matrix.

`Build/Build-LuaTools.ps1` rebuilds the native Lua tools from official, SHA-256-pinned sources using the x64 MSVC toolchain. Dependency licenses and provenance are in `LuaTools`. The application UI libraries retain their package licenses.

## Material UI experiment

`design-previews/mui` is a separate React/MUI visual experiment. Its browser compiler simulation and bytecode inspector are not the desktop backend and are not included in the portable application. The production executable is the WPF application described above.
