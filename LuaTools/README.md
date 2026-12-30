# Bundled Lua tools

The Windows x64 release works offline. Keep the entire LuaTools directory beside the application; copying only the EXE is not sufficient.

## Compiler and syntax validation

lua51, lua52, lua53, lua54 contain official Lua compilers/interpreters built from verified lua.org source archives. Version, source SHA-256 and binary SHA-256 are recorded in lua-manifest.json. Rebuild them with Build/Build-LuaTools.ps1. See LUA-LICENSE.txt.

## Source recovery

unluac.jar is **unluac 1.2.3.569**, official project release **2025-12-23**.

- Project: https://sourceforge.net/projects/unluac/
- Pinned download: https://downloads.sourceforge.net/project/unluac/Unstable/unluac_2025_12_23.jar
- SHA-256: 98be0fa84ac73ca66dce2842a2e4512226f4c611b6500dc96415571fc5538fcc
- Size: 796,256 bytes
- License extracted from this exact JAR: UNLUAC-LICENSE.txt (MIT).

The engine supports standard Lua 5.1–5.4 chunks. Debug metadata improves recovery. Bytecode does not contain original comments; stripped or protected chunks may not yield recoverable source. LuaJIT bytecode is explicitly unsupported. A failed recovery is reported as a failure, never as invented Lua source.

The startup check probes the JAR and runtime locally. Repair is explicit, uses HTTPS, verifies the pinned SHA-256 and JAR manifest, and writes to %LOCALAPPDATA%/KyroBytesLuaTools/Tools. File processing never downloads components.

## Portable Java runtime

java/ is a minimal java.base image made with jlink from **Eclipse Adoptium Temurin 25.0.5.1+2-LTS**, Windows x64. It includes all retained module legal notices and the vendor NOTICE. java/temurin-source-release preserves the source JDK metadata. java-manifest.json records the source/build repositories, commits, jlink invocation and SHA-256 of every delivered runtime file.

- Corresponding source: https://github.com/adoptium/jdk25u/tree/1513e3f76ff3
- Temurin build source: https://github.com/adoptium/temurin-build/tree/8d9fd6fa96e5066571a13823b07c2934e5958d8b
- License: java/legal/java.base/LICENSE, with Classpath Exception in ADDITIONAL_LICENSE_INFO and ASSEMBLY_EXCEPTION.

Java's Windows launcher can fail when its own location contains characters outside the Windows code page. For such install locations, the application copies the bundled runtime offline into a SHA-256 verified user cache with an ASCII path. A Unicode Windows user profile uses a private, per-user SID directory under ProgramData with access restricted to that user and SYSTEM. It does not modify the Windows Java installation, registry or environment. Temporary bytecode snapshots and JAR inputs use generated names in a private work directory and are deleted after processing.

The runtime cache is versioned by the manifest digest. Corrupt runtime files are rejected with a clear error. Repair a damaged full package by extracting the complete release again.

## Source-tree repair

Run ./DownloadTools.ps1 to verify/re-download the pinned JAR in LuaTools. It is noninteractive and fails when integrity verification fails. It does not download arbitrary executables or silently update versions. A downloaded JAR is not a replacement for the full runtime package.