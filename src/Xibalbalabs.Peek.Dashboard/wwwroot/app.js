(() => {
  'use strict';

  const MAX_CLIENT_SESSIONS = 500;
  const sessions = new Map();
  const seen = new Set();
  let paused = false;
  let renderQueued = false;

  const $ = (id) => document.getElementById(id);
  const rows = $('rows');
  const empty = $('empty');
  const conn = $('conn');
  const connText = $('conn-text');
  const count = $('count');
  const filter = $('filter');
  const statusSelect = $('status');
  const issuesOnly = $('issues');
  const pauseButton = $('pause');

  // Everything below writes captured data with textContent only: request paths, headers and
  // messages come from the application under test and must never be treated as HTML.

  function statusClass(s) {
    const code = s.statusCode;
    if (code == null) return 'pending';
    if (code >= 500) return 's5';
    if (code >= 400) return 's4';
    if (code >= 300) return 's3';
    if (code >= 200) return 's2';
    return 'pending';
  }

  function matches(s) {
    const q = filter.value.trim().toLowerCase();
    if (q && !`${s.method || ''} ${s.path || s.title || ''}`.toLowerCase().includes(q)) return false;
    if (issuesOnly.checked && !(s.findingCount > 0)) return false;
    const f = statusSelect.value;
    if (f === 'all') return true;
    const cls = statusClass(s);
    return f === 'errors' ? cls === 's4' || cls === 's5' : cls === f;
  }

  function formatDuration(ms) {
    if (ms == null) return '';
    if (ms < 10) return `${ms.toFixed(1)} ms`;
    if (ms < 1000) return `${Math.round(ms)} ms`;
    return `${(ms / 1000).toFixed(2)} s`;
  }

  function formatTime(iso) {
    const d = new Date(iso);
    const pad = (n, w = 2) => String(n).padStart(w, '0');
    return `${pad(d.getHours())}:${pad(d.getMinutes())}:${pad(d.getSeconds())}.${pad(d.getMilliseconds(), 3)}`;
  }

  function cell(className, text) {
    const td = document.createElement('td');
    if (className) td.className = className;
    if (text != null) td.textContent = text;
    return td;
  }

  function badge(text, className) {
    const span = document.createElement('span');
    span.className = `badge ${className}`;
    span.textContent = text;
    return span;
  }

  function dash() {
    const span = document.createElement('span');
    span.className = 'dash';
    span.textContent = '—';
    return span;
  }

  function buildRow(s, isNew) {
    const tr = document.createElement('tr');
    if (isNew) tr.className = 'fresh';
    tr.dataset.id = s.id;

    tr.append(cell('time', formatTime(s.startedAt)));

    const methodCell = cell();
    methodCell.append(badge(s.method || 'SQL', 'method'));
    tr.append(methodCell);

    const pathCell = cell('path', (s.path ?? s.title ?? '') || '/');
    pathCell.title = pathCell.textContent;
    tr.append(pathCell);

    const statusCell = cell('num');
    statusCell.append(s.statusCode == null ? badge('…', 'pending') : badge(String(s.statusCode), statusClass(s)));
    tr.append(statusCell);

    tr.append(cell('num', s.durationMs == null ? '…' : formatDuration(s.durationMs)));
    tr.append(cell('num queries', String(s.queryCount)));

    const findings = cell();
    if (s.findingCount > 0) {
      const b = badge(`⚠ ${s.findingCount}`, 'finding');
      b.title = `${s.findingCount} finding${s.findingCount === 1 ? '' : 's'}`;
      findings.append(b);
    } else {
      findings.append(dash());
    }
    tr.append(findings);
    return tr;
  }

  function render() {
    renderQueued = false;
    const visible = [...sessions.values()]
      .sort((a, b) => Date.parse(b.startedAt) - Date.parse(a.startedAt))
      .filter(matches);

    rows.replaceChildren(...visible.map((s) => {
      const isNew = !seen.has(s.id);
      seen.add(s.id);
      return buildRow(s, isNew);
    }));

    empty.hidden = visible.length > 0;
    const total = sessions.size;
    count.textContent = total === 0 ? '' : visible.length === total ? `${total} sessions` : `${visible.length} of ${total}`;
  }

  function schedule() {
    if (paused || renderQueued) return;
    renderQueued = true;
    requestAnimationFrame(render);
  }

  function upsert(s) {
    sessions.set(s.id, s);
    if (sessions.size > MAX_CLIENT_SESSIONS) {
      const oldest = [...sessions.values()].sort((a, b) => Date.parse(a.startedAt) - Date.parse(b.startedAt))[0];
      sessions.delete(oldest.id);
      seen.delete(oldest.id);
    }
  }

  function setConnection(state, text) {
    conn.className = `conn ${state}`;
    connText.textContent = text;
  }

  function connect() {
    const source = new EventSource('api/stream');

    source.onopen = () => setConnection('live', 'Live');
    source.onerror = () => setConnection('down', 'Reconnecting…');

    source.addEventListener('snapshot', (e) => {
      sessions.clear();
      for (const s of JSON.parse(e.data)) {
        upsert(s);
        seen.add(s.id);
      }
      schedule();
    });

    source.addEventListener('update', (e) => {
      const update = JSON.parse(e.data);
      if (update.kind === 'Cleared') {
        sessions.clear();
        seen.clear();
      } else if (update.session) {
        upsert(update.session);
      }
      schedule();
    });
  }

  filter.addEventListener('input', schedule);
  statusSelect.addEventListener('change', schedule);
  issuesOnly.addEventListener('change', schedule);

  pauseButton.addEventListener('click', () => {
    paused = !paused;
    pauseButton.textContent = paused ? 'Resume' : 'Pause';
    if (!paused) schedule();
  });

  $('clear').addEventListener('click', async () => {
    try {
      await fetch('api/clear', { method: 'POST' });
    } catch {
      // The stream reports connection problems; nothing else to do here.
    }
  });

  render();
  connect();
})();
