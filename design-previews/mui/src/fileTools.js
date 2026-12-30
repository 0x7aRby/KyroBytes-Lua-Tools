export const sampleSource = `-- A small beginning. A thousand possibilities.
local name = "KyroBytes"
local tools = { "Compiler", "Decompiler", "Community" }

local function greet(user)
    return string.format("Hello, %s!", user)
end

for index, tool in ipairs(tools) do
    print(index, tool, greet(name))
end
`;

export function formatBytes(bytes) {
  if (bytes >= 1048576) return `${(bytes / 1048576).toFixed(1)} MB`;
  if (bytes >= 1024) return `${(bytes / 1024).toFixed(1)} KB`;
  return `${bytes} B`;
}

export function makeEntries(files, mode) {
  const extensions = mode === 'compiler' ? /\.lua$/i : /\.(luac|luc)$/i;
  const seen = new Set();
  const inputs = [...files].map(input => input.file ? input : { file: input, path: input.webkitRelativePath || input.name });
  const entries = inputs.filter(input => extensions.test(input.file.name)).map(({ file, path }) => ({
    id: `${path}:${file.size}:${file.lastModified}`,
    file, name: file.name, path, size: file.size,
  })).filter(file => { if (seen.has(file.id)) return false; seen.add(file.id); return true; });
  return { entries, rejected: files.length - entries.length };
}

// The desktop handler currently emits a base64 container, not Lua bytecode.
export function createPreview(source, name, level, optimize, debug) {
  const replacement = level === 'basic' ? 'local v_$1' : level === 'intermediate' ? 'local _$1' : 'local __$1';
  let transformed = source.replace(/\blocal\s+(\w+)/g, replacement);
  if (level !== 'basic') transformed = transformed.replace(/--.*$/gm, '');
  if (level === 'advanced') transformed = transformed.replace(/\s+/g, ' ');
  const timestamp = new Date().toISOString();
  if (debug) transformed = `-- Compiled by KyroBytes Lua Tools\n-- Source: ${name.replace(/\.lua$/i, '')}\n-- Timestamp: ${timestamp}\n\n${transformed}`;
  const bytes = new TextEncoder().encode(transformed);
  let binary = '';
  for (let offset = 0; offset < bytes.length; offset += 32768) binary += String.fromCharCode(...bytes.subarray(offset, offset + 32768));
  const content = `-- KyroBytes Lua Compiled Bytecode\n-- Size: ${bytes.length} bytes\n-- Compiled: ${timestamp}\n\n-- Bytecode simulation (not actual bytecode)\n${btoa(binary)}\n${optimize ? '\n-- Compilation flags: --optimize --strip-debug\n' : ''}`;
  return { name: name.replace(/\.lua$/i, '.luac'), content, bytes: new TextEncoder().encode(content).length };
}

export function inspectBytes(buffer) {
  const bytes = new Uint8Array(buffer);
  const isLua = bytes.length >= 5 && bytes[0] === 0x1b && bytes[1] === 0x4c && bytes[2] === 0x75 && bytes[3] === 0x61;
  const versionByte = bytes[4];
  const version = isLua ? `${versionByte >> 4}.${versionByte & 15}` : null;
  const hex = Array.from(bytes.subarray(0, 128)).map((byte, index) => `${index % 16 === 0 ? `${index === 0 ? '' : '\n'}${index.toString(16).padStart(4, '0')}   ` : ''}${byte.toString(16).padStart(2, '0')}`).join(' ');
  return { isLua, version, signature: Array.from(bytes.subarray(0, 8), byte => byte.toString(16).padStart(2, '0')).join(' ').toUpperCase() || 'Empty file', hex: hex || 'This file is empty.' };
}

export function downloadOutput(output) {
  const url = URL.createObjectURL(new Blob([output.content], { type: 'text/plain;charset=utf-8' }));
  const anchor = document.createElement('a');
  anchor.href = url;
  anchor.download = output.name;
  document.body.append(anchor);
  anchor.click();
  anchor.remove();
  window.setTimeout(() => URL.revokeObjectURL(url), 1000);
}

export async function droppedFiles(dataTransfer) {
  const items = [...(dataTransfer.items || [])];
  if (!items.length || !items.some(item => typeof item.webkitGetAsEntry === 'function')) return [...dataTransfer.files];
  const walk = async entry => {
    if (!entry) return [];
    if (entry.isFile) return [await new Promise((resolve, reject) => entry.file(file => resolve({ file, path: entry.fullPath.replace(/^\//, '') }), reject))];
    const reader = entry.createReader();
    const results = [];
    while (true) {
      const batch = await new Promise((resolve, reject) => reader.readEntries(resolve, reject));
      if (!batch.length) break;
      for (const child of batch) results.push(...await walk(child));
    }
    return results;
  };
  const entries = items.filter(item => item.kind === 'file').map(item => item.webkitGetAsEntry());
  return (await Promise.all(entries.map(walk))).flat();
}
