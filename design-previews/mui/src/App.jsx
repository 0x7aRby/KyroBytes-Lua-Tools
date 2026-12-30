import { useEffect, useMemo, useRef, useState } from 'react';
import { Alert, Avatar, Box, Card, CardContent, Chip, Collapse, CssBaseline, Divider, Drawer, FormControl, IconButton, InputLabel, LinearProgress, List, ListItem, ListItemButton, ListItemIcon, ListItemText, MenuItem, Paper, Select, Snackbar, Stack, Switch, Tab, Tabs, ThemeProvider, Tooltip, Typography, createTheme, useMediaQuery } from '@mui/material';
import CodeRounded from '@mui/icons-material/CodeRounded';
import TerminalRounded from '@mui/icons-material/TerminalRounded';
import ForumRounded from '@mui/icons-material/ForumRounded';
import ArrowForwardRounded from '@mui/icons-material/ArrowForwardRounded';
import ArrowOutwardRounded from '@mui/icons-material/ArrowOutwardRounded';
import UploadFileRounded from '@mui/icons-material/UploadFileRounded';
import FolderOpenRounded from '@mui/icons-material/FolderOpenRounded';
import InsertDriveFileOutlined from '@mui/icons-material/InsertDriveFileOutlined';
import CheckRounded from '@mui/icons-material/CheckRounded';
import CloseRounded from '@mui/icons-material/CloseRounded';
import ContentCopyRounded from '@mui/icons-material/ContentCopyRounded';
import DeleteOutlineRounded from '@mui/icons-material/DeleteOutlineRounded';
import PlayArrowRounded from '@mui/icons-material/PlayArrowRounded';
import DownloadRounded from '@mui/icons-material/DownloadRounded';
import AutoAwesomeRounded from '@mui/icons-material/AutoAwesomeRounded';
import ChevronRightRounded from '@mui/icons-material/ChevronRightRounded';
import KeyboardArrowDownRounded from '@mui/icons-material/KeyboardArrowDownRounded';
import MenuRounded from '@mui/icons-material/MenuRounded';
import ShieldOutlined from '@mui/icons-material/ShieldOutlined';
import DataObjectRounded from '@mui/icons-material/DataObjectRounded';
import InfoOutlined from '@mui/icons-material/InfoOutlined';
import MemoryRounded from '@mui/icons-material/MemoryRounded';
import ActionButton from './ActionButton.jsx';
import { createPreview, downloadOutput, droppedFiles, formatBytes, inspectBytes, makeEntries, sampleSource } from './fileTools.js';

const workspaces = [
  { id: 'compiler', name: 'Compiler', description: 'Build & transform', icon: <TerminalRounded /> },
  { id: 'decompiler', name: 'Decompiler', description: 'Inspect & recover', icon: <CodeRounded /> },
  { id: 'community', name: 'Community', description: 'Connect & create', icon: <ForumRounded /> },
];
const invite = 'https://discord.gg/KyroBytes';

const theme = createTheme({
  palette: { mode: 'dark', primary: { main: '#65e5ca', contrastText: '#09271f' }, secondary: { main: '#a5a8ff' }, background: { default: '#0b1118', paper: '#111b24' }, text: { primary: '#eef5f8', secondary: '#879ba9' }, divider: '#24333e', success: { main: '#65e5ca' }, warning: { main: '#eabe72' }, error: { main: '#ff9595' } },
  typography: { fontFamily: 'Inter, "Segoe UI Variable Text", "Segoe UI", system-ui, sans-serif', fontSize: 13, button: { textTransform: 'none', fontWeight: 650, letterSpacing: '-0.1px' }, h1: { fontSize: 'clamp(2rem, 3vw, 2.75rem)', fontWeight: 670, letterSpacing: '-1.4px', lineHeight: 1.17 }, h2: { fontSize: '1.12rem', fontWeight: 650, letterSpacing: '-0.35px' }, body2: { lineHeight: 1.7 } },
  shape: { borderRadius: 16 },
  motion: { reducedMotion: 'system' },
  components: {
    MuiCssBaseline: { styleOverrides: { body: { backgroundColor: '#0b1118' }, '::selection': { background: '#65e5ca44' } } },
    MuiCard: { defaultProps: { elevation: 0 }, styleOverrides: { root: { border: '1px solid #24333e', borderRadius: 26, backgroundImage: 'none', overflow: 'hidden' } } },
    MuiButton: { defaultProps: { disableElevation: true }, styleOverrides: { root: { borderRadius: 13, padding: '10px 16px', minHeight: 42, whiteSpace: 'nowrap' }, outlined: { borderColor: '#344650', color: '#c2d1da' }, contained: { background: 'linear-gradient(110deg, #7cebd1, #43cdbd)', '&:hover': { background: 'linear-gradient(110deg, #99f3de, #62dfcb)' } } } },
    MuiIconButton: { styleOverrides: { root: { borderRadius: 11 } } },
    MuiSwitch: { styleOverrides: { switchBase: { '&.Mui-checked': { color: '#75e7cd', '& + .MuiSwitch-track': { backgroundColor: '#53c8b0', opacity: 0.38 } } }, track: { backgroundColor: '#687e8d' } } },
    MuiChip: { styleOverrides: { root: { fontWeight: 550, fontSize: 10, letterSpacing: 0.2, height: 26, background: '#1b2a34', color: '#a1b3be' }, outlined: { borderColor: '#2b3e49', background: 'transparent' } } },
    MuiTab: { styleOverrides: { root: { textTransform: 'none', minHeight: 43, minWidth: 76, fontSize: 12, fontWeight: 600 } } },
    MuiSelect: { styleOverrides: { select: { fontSize: 12.5, paddingTop: 12, paddingBottom: 12 } } },
    MuiOutlinedInput: { styleOverrides: { root: { background: '#0d1720', borderRadius: 12, '& fieldset': { borderColor: '#30424e' }, '&:hover fieldset': { borderColor: '#526d7a' } } } },
    MuiTooltip: { defaultProps: { arrow: true } },
    MuiAlert: { styleOverrides: { root: { borderRadius: 14 } } },
  },
});

function Eyebrow({ children }) { return <Typography component="p" className="eyebrow">{children}</Typography>; }
function SectionTitle({ number, title, aside }) { return <div className="section-title"><span className="section-number">{number}</span><Typography variant="h2">{title}</Typography>{aside && <span className="section-aside">{aside}</span>}</div>; }
function Setting({ title, subtitle, checked, onChange, disabled = false }) { return <div className="setting"><div><Typography className="setting-title">{title}</Typography><Typography className="muted small">{subtitle}</Typography></div><Switch size="small" disabled={disabled} checked={checked} onChange={onChange} slotProps={{ input: { 'aria-label': title } }} /></div>; }

function Sidebar({ page, onNavigate, animations, onAnimations, systemReduced }) {
  return <div className="sidebar-inner">
    <a className="brand" href="#compiler" onClick={event => { event.preventDefault(); onNavigate('compiler'); }} aria-label="KyroBytes compiler"><span className="brand-symbol"><DataObjectRounded /></span><span>kyrobytes<span className="brand-dot">.</span></span></a>
    <div className="sidebar-content"><Eyebrow>YOUR WORKSPACE</Eyebrow><List className="workspace-list" disablePadding>{workspaces.map((workspace, index) => <ListItem key={workspace.id} disablePadding><ListItemButton selected={page === workspace.id} onClick={() => onNavigate(workspace.id)} aria-current={page === workspace.id ? 'page' : undefined} className="nav-item"><ListItemIcon>{workspace.icon}</ListItemIcon><ListItemText primary={workspace.name} secondary={workspace.description} /><span className="nav-number">0{index + 1}</span></ListItemButton></ListItem>)}</List></div>
    <div className="sidebar-bottom"><Paper elevation={0} className="local-card"><span className="local-icon"><ShieldOutlined /></span><Typography>Yours, locally.</Typography><Typography className="muted small">Your files stay on this device.</Typography><span className="local-dot" /></Paper><div className="motion-setting"><span>Fluid motion</span><Tooltip title={systemReduced ? 'Windows reduced motion is active.' : 'Toggle interface animations'}><span><Switch size="small" checked={animations && !systemReduced} disabled={systemReduced} onChange={onAnimations} slotProps={{ input: { 'aria-label': 'Fluid motion' } }} /></span></Tooltip></div><Divider /><div className="sidebar-footnote"><span>Lua tools</span><span>DESIGN / 01</span></div></div>
  </div>;
}

function Workspace({ mode, notify }) {
  const isCompiler = mode === 'compiler';
  const [files, setFiles] = useState([]);
  const [selectedId, setSelectedId] = useState(null);
  const [selectionFeedback, setSelectionFeedback] = useState(null);
  const [folderFeedback, setFolderFeedback] = useState(null);
  const [level, setLevel] = useState('basic');
  const [optimize, setOptimize] = useState(true);
  const [debug, setDebug] = useState(false);
  const [dragging, setDragging] = useState(false);
  const [busy, setBusy] = useState(false);
  const [progress, setProgress] = useState(0);
  const [outputs, setOutputs] = useState([]);
  const [inspection, setInspection] = useState(null);
  const [source, setSource] = useState('');
  const [sourceError, setSourceError] = useState('');
  const [tab, setTab] = useState(0);
  const [showLog, setShowLog] = useState(false);
  const [logs, setLogs] = useState([]);
  const [runFeedback, setRunFeedback] = useState(null);
  const [summary, setSummary] = useState(isCompiler ? 'Ready for your next idea.' : 'Ready to inspect a compiled file.');
  const [elapsed, setElapsed] = useState(null);
  const fileInput = useRef();
  const folderInput = useRef();
  const busyRef = useRef(false);
  const alive = useRef(true);
  const dragDepth = useRef(0);
  const selected = files.find(file => file.id === selectedId) || files[0];
  const totalSize = files.reduce((sum, file) => sum + file.size, 0);
  useEffect(() => { alive.current = true; return () => { alive.current = false; }; }, []);
  useEffect(() => {
    let current = true;
    setSourceError('');
    setSource('');
    if (!selected || !isCompiler) { setSource(''); return; }
    if (selected.size > 5 * 1048576) { setSource(''); setSourceError('Source preview is limited to 5 MB per file. Smaller files are easier to inspect.'); return; }
    selected.file.text().then(text => { if (current) setSource(text); }).catch(() => { if (current) setSourceError('This file could not be read.'); });
    return () => { current = false; };
  }, [selected?.id, isCompiler]);
  const log = (text, kind = 'info') => setLogs(previous => [...previous.slice(-99), { time: new Date().toLocaleTimeString([], { hour12: false }), text, kind }]);

  function selectFiles(inputFiles, origin = 'files') {
    if (busyRef.current) return;
    const { entries, rejected } = makeEntries([...inputFiles], mode);
    if (!entries.length) { notify(`Choose ${isCompiler ? '.lua source' : '.luac or .luc bytecode'} files.`, 'warning'); return; }
    setFiles(entries); setSelectedId(entries[0].id); setOutputs([]); setInspection(null); setProgress(0); setElapsed(null); setTab(0); setRunFeedback(null);
    setSummary(`${entries.length} ${entries.length === 1 ? 'file' : 'files'} selected · ${formatBytes(entries.reduce((sum, file) => sum + file.size, 0))}`);
    const feedback = { kind: 'success', label: origin === 'folder' ? 'Folder selected' : 'Files selected', id: Date.now() };
    if (origin === 'folder') setFolderFeedback(feedback); else if (origin === 'files') setSelectionFeedback(feedback);
    log(`Selected ${entries.length} ${isCompiler ? 'source' : 'bytecode'} file(s).`);
    if (rejected) notify(`${rejected} unsupported or duplicate ${rejected === 1 ? 'file was' : 'files were'} skipped.`, 'info');
  }
  function clearSelection() {
    if (busyRef.current) return null;
    setFiles([]); setSelectedId(null); setOutputs([]); setInspection(null); setProgress(0); setElapsed(null); setRunFeedback(null); setTab(0); setSummary('Selection cleared. Ready when you are.');
    log('Cleared the file selection.'); return 'Cleared';
  }
  async function run() {
    if (!files.length || busyRef.current) return null;
    busyRef.current = true; setBusy(true); setProgress(0); setOutputs([]); setInspection(null); setRunFeedback(null);
    const started = performance.now();
    log(isCompiler ? 'Starting a simulated preview build.' : 'Reading bytecode signatures and file headers.');
    const results = []; let failures = 0;
    try {
      await new Promise(resolve => requestAnimationFrame(resolve));
      for (let index = 0; index < files.length; index++) {
        const entry = files[index];
        try {
          if (isCompiler) {
            if (entry.size > 5 * 1048576) throw new Error('Maximum preview size is 5 MB per source file.');
            const text = await entry.file.text();
            const output = createPreview(text, entry.name, level, optimize, debug);
            results.push({ ...output, id: entry.id });
            log(`${entry.name} → ${output.name}`, 'ok');
          } else {
            const info = inspectBytes(await entry.file.slice(0, 128).arrayBuffer());
            results.push({ ...info, id: entry.id, name: entry.name, size: entry.size });
            log(`${entry.name}: ${info.isLua ? `Lua ${info.version} signature detected` : 'no standard Lua signature'}.`, info.isLua ? 'ok' : 'info');
          }
        } catch (error) { failures++; log(`${entry.name}: ${error.message}`, 'error'); }
        if (!alive.current) return null;
        setProgress(Math.round(((index + 1) / files.length) * 100));
        await new Promise(resolve => requestAnimationFrame(resolve));
      }
      if (isCompiler) setOutputs(results); else setInspection(results.length ? results : null);
      setTab(results.length ? 1 : 0);
      setElapsed(`${((performance.now() - started) / 1000).toFixed(2)}s`);
      setSummary(failures ? `${results.length} completed · ${failures} failed. Check the log.` : isCompiler ? `${results.length} preview ${results.length === 1 ? 'file' : 'files'} ready to download.` : `${results.length} ${results.length === 1 ? 'file' : 'files'} inspected. Source recovery requires the desktop app.`);
      if (failures) { setShowLog(true); notify('Some files could not be processed. Check the activity log.', 'warning'); }
      return { kind: failures ? 'error' : 'success', label: failures ? (results.length ? 'Some files failed' : 'Unable to finish') : isCompiler ? 'Preview ready' : 'Files inspected' };
    } finally { busyRef.current = false; if (alive.current) setBusy(false); }
  }
  async function copyText(text) { await navigator.clipboard.writeText(text); return 'Copied'; }
  const paneTitle = tab === 0 ? (selected?.name || 'Your source, in focus') : isCompiler ? 'Preview output' : 'Bytecode inspection';
  const code = tab === 0 ? source : outputs.find(output => output.id === selected?.id)?.content || '';

  return <div className="page-enter">
    <header className="page-heading"><div><Eyebrow><span className="eyebrow-line" />{isCompiler ? 'SOURCE → PREVIEW' : 'BYTECODE → INSIGHT'}</Eyebrow><Typography variant="h1" component="h1">{isCompiler ? <>A little code.<br /><span className="gradient-text">A lot of possibility.</span></> : <>See what’s inside.<br /><span className="gradient-text">Find your next step.</span></>}</Typography><Typography className="page-description">{isCompiler ? 'Your Lua workspace, with room to think. Select your sources and shape a preview.' : 'Inspect your Lua bytecode locally. Recover the actual source in the desktop app.'}</Typography></div><div className="heading-stamp"><span className="status-orbit"><span /></span><span>{busy ? 'In progress' : 'Ready when you are'}</span></div></header>
    <div className="workspace-grid" aria-busy={busy} aria-describedby={busy ? `${mode}-progress` : undefined}>
      <Card className="source-card"><CardContent><SectionTitle number="01" title={isCompiler ? 'Add your source' : 'Add your bytecode'} aside={<Stack direction="row" alignItems="center" gap={0.5}><Chip size="small" label={isCompiler ? '.LUA' : '.LUAC / .LUC'} variant="outlined" /><Tooltip title="Clear selected files"><span><ActionButton iconOnly icon={<CloseRounded />} size="small" aria-label="Clear selected files" disabled={busy || !files.length} onClick={clearSelection} /></span></Tooltip></Stack>} />
        <Box className={`drop-zone ${dragging ? 'is-dragging' : ''} ${files.length ? 'has-files' : ''}`} onDragEnter={event => { event.preventDefault(); if (!busy) { dragDepth.current++; setDragging(true); } }} onDragOver={event => { event.preventDefault(); event.dataTransfer.dropEffect = busy ? 'none' : 'copy'; }} onDragLeave={event => { event.preventDefault(); dragDepth.current--; if (dragDepth.current <= 0) setDragging(false); }} onDrop={async event => { event.preventDefault(); dragDepth.current = 0; setDragging(false); if (busy) return; try { const incoming = await droppedFiles(event.dataTransfer); selectFiles(incoming, 'drop'); } catch (error) { notify(`Could not read dropped items: ${error.message}`, 'error'); } }}>
          <div className="upload-symbol"><UploadFileRounded /></div><Typography className="drop-title">{dragging ? 'Let it land.' : isCompiler ? 'Drop your Lua files here' : 'Drop compiled files here'}</Typography><Typography className="muted small">{isCompiler ? 'A single file, or your whole folder.' : 'We’ll read the header. Your file stays here.'}</Typography><Stack direction="row" className="file-actions" useFlexGap flexWrap="wrap" justifyContent="center" gap={1}>
            <ActionButton variant="outlined" size="small" icon={<FolderOpenRounded />} reserve="Files selected" disabled={busy} feedback={selectionFeedback} onClick={() => fileInput.current.click()}>Browse files</ActionButton>
            <ActionButton size="small" reserve="Folder selected" disabled={busy} feedback={folderFeedback} onClick={() => folderInput.current.click()}>Choose folder</ActionButton>
          </Stack><input className="hidden-input" type="file" ref={fileInput} accept={isCompiler ? '.lua' : '.luac,.luc'} multiple onChange={event => { if (event.target.files.length) selectFiles(event.target.files); event.target.value = ''; }} aria-label="Select local files" tabIndex={-1} /><input className="hidden-input" type="file" ref={folderInput} webkitdirectory="" directory="" multiple onChange={event => { if (event.target.files.length) selectFiles(event.target.files, 'folder'); event.target.value = ''; }} aria-label="Select a local folder" tabIndex={-1} />
        </Box>
        {files.length ? <div className="queue"><div className="queue-heading"><span>{files.length} {files.length === 1 ? 'file' : 'files'} · {formatBytes(totalSize)}</span></div><List disablePadding className="file-list">{files.map(entry => <ListItem key={entry.id} disablePadding><ListItemButton className="file-row" selected={selected?.id === entry.id} onClick={() => setSelectedId(entry.id)}><ListItemIcon><InsertDriveFileOutlined /></ListItemIcon><ListItemText primary={entry.name} secondary={entry.path !== entry.name ? entry.path : isCompiler ? 'Lua source file' : 'Compiled Lua file'} slotProps={{ primary: { noWrap: true }, secondary: { noWrap: true } }} /><span className="file-size">{formatBytes(entry.size)}</span>{outputs.some(output => output.id === entry.id) && <CheckRounded className="file-complete" />}</ListItemButton></ListItem>)}</List></div> : <div className="empty-note"><span className="tiny-dot" /><span>{isCompiler ? 'Something good starts with a file.' : 'Your bytecode queue will appear here.'}</span>{isCompiler && <ActionButton size="small" className="sample-button" onClick={() => { selectFiles([new File([sampleSource], 'hello-kyrobytes.lua', { type: 'text/plain' })], 'sample'); return 'Sample loaded'; }} reserve="Sample loaded">Try sample</ActionButton>}</div>}
      </CardContent></Card>
      <Card className="settings-card"><CardContent><SectionTitle number="02" title={isCompiler ? 'Make it yours' : 'A closer look'} />{isCompiler ? <><FormControl fullWidth size="small" className="transform-select"><InputLabel id="transform-label">Transformation</InputLabel><Select labelId="transform-label" value={level} label="Transformation" disabled={busy} onChange={event => setLevel(event.target.value)}><MenuItem value="basic">Basic · rename variables</MenuItem><MenuItem value="intermediate">Intermediate · remove comments</MenuItem><MenuItem value="advanced">Advanced · compact source</MenuItem></Select></FormControl><Typography className="muted small setting-hint">{level === 'basic' ? 'Start simple. Give local variables a new name.' : level === 'intermediate' ? 'Rename local variables and strip line comments.' : 'A compact illustration, not a production obfuscator.'}</Typography><Divider className="settings-divider" /><Setting title="Optimization flags" subtitle="Include flags in the preview" disabled={busy} checked={optimize} onChange={() => !busy && setOptimize(!optimize)} /><Setting title="Debug information" subtitle="Keep source names & timestamps" disabled={busy} checked={debug} onChange={() => !busy && setDebug(!debug)} /></> : <><div className="inspect-steps"><span><MemoryRounded />Lua signature & version</span><span><DataObjectRounded />First 128 bytes, in hex</span><span><ShieldOutlined />Local reading, zero uploads</span></div><Alert severity="info" icon={<InfoOutlined fontSize="small" />} className="engine-note">Source recovery uses the native desktop engine. This preview inspects files.</Alert></>}
        <ActionButton fullWidth variant="contained" className="main-action" icon={isCompiler ? <PlayArrowRounded /> : <CodeRounded />} reserve={isCompiler ? 'Some files failed' : 'Files inspected'} busy={busy} busyLabel={isCompiler ? 'Building preview…' : 'Inspecting files…'} disabled={!files.length} feedback={runFeedback} onClick={run} onError={error => { log(error.message, 'error'); notify(error.message, 'error'); }}>{isCompiler ? 'Build preview' : 'Inspect bytecode'}</ActionButton><div className="action-note"><span className="tiny-dot" />{isCompiler ? 'Simulated output · not executable bytecode' : 'Real file inspection · no simulated recovery'}</div>
      </CardContent></Card>
    </div>
    <Card className="editor-card"><div className="editor-toolbar"><div className="editor-name"><span className="editor-file-icon"><DataObjectRounded /></span><Typography noWrap>{paneTitle}</Typography>{selected && <Chip label={formatBytes(selected.size)} size="small" />}</div><Tabs value={tab} onChange={(_, value) => setTab(value)} aria-label="File preview" className="editor-tabs"><Tab label={isCompiler ? 'Source' : 'Selected file'} /><Tab label={isCompiler ? 'Output' : 'Inspection'} disabled={isCompiler ? !outputs.length : !inspection} /></Tabs></div><Divider />
      {tab === 1 && !isCompiler && inspection ? <div className="inspection-results">{inspection.map(info => <Paper key={info.id} elevation={0} className="inspection-result"><div className="inspection-heading"><Typography>{info.name}</Typography><Chip color={info.isLua ? 'success' : 'default'} label={info.isLua ? `Lua ${info.version}` : 'Unknown signature'} size="small" /></div><Typography className="muted small">{formatBytes(info.size)} · {info.signature}</Typography><pre className="hex-preview">{info.hex}</pre></Paper>)}</div> : selected && isCompiler ? <div className="code-surface">{sourceError && tab === 0 ? <Alert severity="warning">{sourceError}</Alert> : <><div className="code-lines" aria-hidden="true">{code.split('\n').slice(0, 400).map((_, index) => <span key={index}>{index + 1}</span>)}</div><pre className="code-preview" tabIndex={0} aria-label={tab === 0 ? 'Lua source preview' : 'Simulated output preview'}><code>{code.split('\n').slice(0, 400).join('\n') || (tab === 1 ? 'No output was created for this file. Check the activity log.' : selected.size === 0 ? 'This source file is empty.' : 'Reading your file…')}</code></pre>{code && <Tooltip title={tab === 0 ? 'Copy source' : 'Copy simulated output'}><span className="code-copy"><ActionButton iconOnly icon={<ContentCopyRounded />} aria-label={tab === 0 ? 'Copy source' : 'Copy simulated output'} onClick={() => copyText(code)} onError={() => notify('Clipboard access failed. You can select and copy the preview text.', 'error')} /></span></Tooltip>}</> }</div> : <div className="editor-empty"><div className="code-motif" aria-hidden="true"><span>local</span> something = <span>possible</span><b>▌</b></div><Typography className="muted small">{isCompiler ? 'Select a source file to see it here.' : selected ? `${selected.name} is ready. Inspect its real header to continue.` : 'Select a compiled file to begin a local inspection.'}</Typography></div>}
      {outputs.length > 0 && <div className="download-list">{outputs.map(output => <div key={output.id}><span><CheckRounded /><strong>{output.name}</strong><small>{formatBytes(output.bytes)}</small></span><ActionButton size="small" icon={<DownloadRounded />} reserve="Download started" onClick={() => { downloadOutput(output); return 'Download started'; }} onError={() => notify('Could not start the download.', 'error')}>Download</ActionButton></div>)}</div>}
    </Card>
    <Card className="activity-card"><div className="activity-header"><span className={`activity-indicator ${busy ? 'working' : ''}`} /><div className="activity-summary"><Typography>Activity<span className="activity-time">{elapsed}</span></Typography><Typography className="muted small" noWrap role="status">{summary}</Typography></div><ActionButton size="small" icon={<KeyboardArrowDownRounded className={showLog ? 'rotate-up' : ''} />} reserve="Show log" aria-expanded={showLog} aria-controls={`${mode}-session-log`} onClick={() => { setShowLog(!showLog); }}>{showLog ? 'Hide log' : 'Show log'}</ActionButton></div>{busy && <LinearProgress id={`${mode}-progress`} variant="determinate" value={progress} aria-label={isCompiler ? 'Preview build progress' : 'Inspection progress'} />}<Collapse in={showLog} timeout="auto"><div className="log-toolbar"><span>SESSION LOG</span><Stack direction="row" gap={0.5}><ActionButton iconOnly size="small" icon={<ContentCopyRounded />} aria-label="Copy session log" disabled={!logs.length} onClick={() => copyText(logs.map(entry => `[${entry.time}] ${entry.text}`).join('\n'))} onError={() => notify('Clipboard access failed.', 'error')} /><ActionButton iconOnly size="small" icon={<DeleteOutlineRounded />} aria-label="Clear session log" disabled={busy || !logs.length} onClick={() => { setLogs([]); return 'Log cleared'; }} /></Stack></div><div className="log-output" id={`${mode}-session-log`} tabIndex={0} aria-label="Session log">{logs.length ? logs.map((entry, index) => <div key={`${entry.time}-${index}`} className={entry.kind}><time>{entry.time}</time><span>{entry.text}</span></div>) : <span className="muted">A fresh start. Activity will appear here.</span>}</div></Collapse></Card>
    <footer className="workspace-footer"><span><ShieldOutlined />Files never leave your device</span><span>{isCompiler ? 'Preview engine' : 'Desktop engine for source recovery'}<i />Material UI</span></footer>
  </div>;
}

function Community({ notify }) {
  return <div className="page-enter community-page"><header className="page-heading"><div><Eyebrow><span className="eyebrow-line" />BETTER, TOGETHER</Eyebrow><Typography variant="h1" component="h1">Good code.<br /><span className="gradient-text">Great company.</span></Typography><Typography className="page-description">A place for Lua questions, useful feedback and your next idea.</Typography></div></header><Card className="community-card"><CardContent><div className="community-glow" aria-hidden="true" /><div className="community-symbol"><ForumRounded /></div><Chip label="THE KYROBYTES COMMUNITY" variant="outlined" className="community-chip" /><Typography component="h2" className="community-title">Make something.<br />Then tell us about it.</Typography><Typography className="community-description">Get help with a tricky file, share what you’re building,<br className="desktop-break" /> or help shape the tools you use every day.</Typography><Stack direction="row" gap={1.5} flexWrap="wrap" useFlexGap><ActionButton variant="contained" icon={<ArrowOutwardRounded />} reserve="Invite opened" onClick={() => { const opened = window.open('about:blank', '_blank'); if (!opened) throw new Error('Your browser blocked the invite window.'); opened.opener = null; opened.location.replace(invite); return 'Invite opened'; }} onError={() => notify('Could not open the invite. Copy the link and open it in your browser.', 'error')}>Join Discord</ActionButton><ActionButton variant="outlined" icon={<ContentCopyRounded />} reserve="Invite copied" onClick={async () => { await navigator.clipboard.writeText(invite); return 'Invite copied'; }} onError={() => notify('Could not copy the invite. Select the link below to copy it manually.', 'error')}>Copy invite</ActionButton></Stack><a className="invite-link" href={invite} target="_blank" rel="noopener noreferrer">discord.gg/KyroBytes <ArrowOutwardRounded /></a></CardContent></Card><Paper elevation={0} className="support-hint"><span><ForumRounded /></span><div><Typography variant="h2">A little context goes a long way.</Typography><Typography className="muted">Share the tool, the file type and the exact error. Copy your session log for a faster answer.</Typography></div></Paper></div>;
}

export default function App() {
  const [page, setPage] = useState('compiler');
  const [drawer, setDrawer] = useState(false);
  const [animations, setAnimations] = useState(true);
  const [snack, setSnack] = useState(null);
  const systemReduced = useMediaQuery('(prefers-reduced-motion: reduce)');
  const mobile = useMediaQuery('(max-width: 800px)');
  const activeTheme = useMemo(() => ({ ...theme, motion: { ...theme.motion, reducedMotion: animations ? 'system' : 'always' } }), [animations]);
  const notify = (message, severity = 'error') => setSnack({ message, severity, id: Date.now() });
  function navigate(next) { setPage(next); setDrawer(false); }
  useEffect(() => {
    const handler = event => { if (event.altKey && ['1', '2', '3'].includes(event.key) && !event.ctrlKey && !event.metaKey) { event.preventDefault(); navigate(workspaces[Number(event.key) - 1].id); } };
    window.addEventListener('keydown', handler); return () => window.removeEventListener('keydown', handler);
  }, []);
  const sidebar = <Sidebar page={page} onNavigate={navigate} animations={animations} onAnimations={() => setAnimations(!animations)} systemReduced={systemReduced} />;
  return <ThemeProvider theme={activeTheme}><CssBaseline /><div className="app" data-motion={animations && !systemReduced ? 'on' : 'off'}><a href="#workspace-main" className="skip-link">Skip to workspace</a>{!mobile && <aside className="sidebar">{sidebar}</aside>}<Drawer open={drawer} onClose={() => setDrawer(false)} slotProps={{ paper: { className: 'mobile-drawer' } }}>{sidebar}</Drawer><div className="app-main"><header className="topbar"><div className="breadcrumb">{mobile && <IconButton aria-label="Open navigation" onClick={() => setDrawer(true)}><MenuRounded /></IconButton>}<span>Workspace</span><ChevronRightRounded /><strong>{workspaces.find(workspace => workspace.id === page).name}</strong></div><div className="topbar-meta"><Chip icon={<AutoAwesomeRounded />} label="MUI preview" className="preview-badge" /><span className="topbar-divider" /><Tooltip title="An independent design comparison. The WPF app is unchanged."><span className="topbar-caption">Made for focus</span></Tooltip></div></header><Box component="main" id="workspace-main" className="main-content" tabIndex={-1}>{/* Keep workspaces mounted so navigation preserves local queues and running jobs. */}<div hidden={page !== 'compiler'}><Workspace mode="compiler" notify={notify} /></div><div hidden={page !== 'decompiler'}><Workspace mode="decompiler" notify={notify} /></div><div hidden={page !== 'community'}><Community notify={notify} /></div></Box></div><Snackbar key={snack?.id} open={!!snack} autoHideDuration={6000} onClose={() => setSnack(null)} anchorOrigin={{ vertical: 'bottom', horizontal: 'center' }}><Alert severity={snack?.severity || 'info'} onClose={() => setSnack(null)} variant="filled">{snack?.message}</Alert></Snackbar></div></ThemeProvider>;
}
