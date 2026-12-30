# KyroBytes · Material UI preview

An independent React + Material UI design comparison. It does not replace or modify the WPF application.

## Run locally

```powershell
cd design-previews/mui
npm ci
npm run dev
```

Open the local URL Vite prints. For a production check: `npm run build`, then `npm run preview`.

If Node reports `UNABLE_TO_VERIFY_LEAF_SIGNATURE` on this Windows machine, use the operating system's trusted certificate store for the current terminal, then retry:

```powershell
$env:NODE_OPTIONS='--use-system-ca'
npm ci
```

Do not disable TLS certificate verification.

## What works

- Compiler, Decompiler and Community workspaces, responsive drawer navigation, keyboard shortcuts Alt+1/2/3, keyboard focus and system reduced-motion support.
- Real local file and folder selection, drag and drop, queue removal, source inspection and activity logs. Folder input reads the selected folder and subfolders, filters supported extensions and preserves relative paths in the queue.
- Compiler transforms the selected UTF-8 Lua source and creates downloadable **simulated** `.luac` preview files using the current desktop preview container format. These are base64 source containers, not executable Lua bytecode. Basic/intermediate/advanced settings illustrate source transformations; they are not a robust Lua obfuscator. The browser strips line comments before compacting whitespace so a leading comment cannot erase the entire advanced preview.
- Bytecode inspection reads actual signature bytes and a hex excerpt. Real Lua decompilation requires the desktop engine and is intentionally not simulated here.
- Actual clipboard copying, output downloads, Discord invite opening and animated action results. A canceled file dialog produces no success confirmation. Browser restrictions and failures produce visible error feedback.
- Files stay in browser memory. No file upload, service request, persistence, account or notification permission is used. Discord opens an external site only when requested. This preview uses inline action confirmation instead of Windows notifications.

## Libraries

Material UI supplies navigation, buttons, cards, switches, inputs, tooltips, tabs, alerts, progress and SVG icons. Theme and CSS customize colors, spacing and motion while retaining the library components. Exact resolved dependency versions are recorded in `package-lock.json`.

## Scope

No backend connection, genuine compilation/decompilation or desktop integration. Downloads use the browser's normal save behavior. Multiple output files are downloaded individually to avoid browser multi-download restrictions. Clipboard needs localhost or another secure context. The browser controls folder-picker support and cancellation behavior.
