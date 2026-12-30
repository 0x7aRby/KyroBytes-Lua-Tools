import { useEffect, useLayoutEffect, useRef, useState } from 'react';
import { Button, CircularProgress } from '@mui/material';
import CheckRounded from '@mui/icons-material/CheckRounded';
import ErrorOutlineRounded from '@mui/icons-material/ErrorOutlineRounded';

export default function ActionButton({ children, icon, reserve, onClick, feedback, busy = false, busyLabel = 'Working…', iconOnly = false, onError, className = '', ...props }) {
  const [state, setState] = useState(null);
  const timer = useRef();
  const mounted = useRef(true);
  const previousView = useRef(null);
  const [outgoing, setOutgoing] = useState(null);
  useEffect(() => { mounted.current = true; return () => { mounted.current = false; clearTimeout(timer.current); }; }, []);
  const show = value => {
    clearTimeout(timer.current);
    if (!mounted.current) return;
    setState(value ? { ...value, id: Date.now() } : null);
    if (value && value.kind !== 'busy') timer.current = setTimeout(() => { if (mounted.current) setState(null); }, 2200);
  };
  useEffect(() => { if (feedback) show(feedback); }, [feedback]);
  useEffect(() => { if (busy) { clearTimeout(timer.current); setState(null); } }, [busy]);
  const current = busy ? { kind: 'busy', label: busyLabel, id: 'busy' } : state;
  const currentIcon = current?.kind === 'busy' ? <CircularProgress color="inherit" size={17} thickness={4} /> : current?.kind === 'success' ? <CheckRounded /> : current?.kind === 'error' ? <ErrorOutlineRounded /> : icon;
  const label = current?.label || children;
  const signature = `${current?.kind || 'default'}-${current?.id || ''}-${typeof label === 'string' ? label : ''}`;
  const view = { label, icon: currentIcon, signature };
  useLayoutEffect(() => {
    const previous = previousView.current;
    previousView.current = view;
    if (!previous || previous.signature === signature) return;
    setOutgoing(previous);
    const cleanup = setTimeout(() => setOutgoing(null), 350);
    return () => clearTimeout(cleanup);
  }, [signature]);
  async function handleClick(event) {
    try {
      const result = await onClick?.(event);
      if (result) show(typeof result === 'string' ? { kind: 'success', label: result } : result);
    } catch (error) {
      show({ kind: 'error', label: 'Try again' });
      onError?.(error);
    }
  }
  return <Button {...props} onClick={handleClick} disabled={props.disabled || busy} className={`action-button ${iconOnly ? 'icon-action' : ''} ${busy ? 'is-busy' : ''} ${current?.kind || ''} ${className}`} aria-label={props['aria-label'] || (typeof children === 'string' ? children : undefined)}>
    <span className="button-icon-slot" aria-hidden="true">{outgoing && <span className="roll-out" key={`old-icon-${outgoing.signature}`}>{outgoing.icon}</span>}<span className={outgoing ? 'roll-in' : ''} key={`icon-${signature}`}>{currentIcon}</span></span>
    {!iconOnly && <span className="button-label-slot"><span className="button-measure" aria-hidden="true">{reserve || children}</span>{outgoing && <span className="roll-out" aria-hidden="true" key={`old-text-${outgoing.signature}`}>{outgoing.label}</span>}<span className={outgoing ? 'roll-in' : ''} key={`text-${signature}`}>{label}</span></span>}
    <span className="sr-only" role="status" aria-live="polite">{current?.kind !== 'busy' ? current?.label : ''}</span>
  </Button>;
}
