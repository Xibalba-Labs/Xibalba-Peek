(() => {
  'use strict';

  // Everything below writes captured data with textContent / text nodes only: request paths,
  // headers, SQL and exception messages come from the application under test and must never
  // be treated as HTML.

  const MAX_CLIENT_SESSIONS = 500;
  const sessions = new Map();
  const seen = new Set();
  let paused = false;
  let renderQueued = false;
  let currentView = 'requests';
  let currentSessionId = null;
  let detailTimer = null;
  let exceptionsTimer = null;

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

  // ---------- small DOM helpers ----------

  function el(tag, props, ...children) {
    const node = document.createElement(tag);
    if (props) {
      for (const [key, value] of Object.entries(props)) {
        if (value == null || value === false) continue;
        if (key === 'class') node.className = value;
        else if (key === 'text') node.textContent = value;
        else if (key === 'dataset') Object.assign(node.dataset, value);
        else if (key.startsWith('on')) node.addEventListener(key.slice(2), value);
        else node.setAttribute(key, value === true ? '' : value);
      }
    }
    for (const child of children.flat()) {
      if (child == null || child === false) continue;
      node.append(child.nodeType ? child : document.createTextNode(String(child)));
    }
    return node;
  }

  function badge(text, className) {
    return el('span', { class: `badge ${className}`, text });
  }

  function statusClass(code) {
    if (code == null) return 'pending';
    if (code >= 500) return 's5';
    if (code >= 400) return 's4';
    if (code >= 300) return 's3';
    if (code >= 200) return 's2';
    return 'pending';
  }

  function formatDuration(ms) {
    if (ms == null) return '';
    if (ms < 10) return `${ms.toFixed(1)} ms`;
    if (ms < 1000) return `${Math.round(ms)} ms`;
    return `${(ms / 1000).toFixed(2)} s`;
  }

  function formatClock(iso) {
    const d = new Date(iso);
    const pad = (n, w = 2) => String(n).padStart(w, '0');
    return `${pad(d.getHours())}:${pad(d.getMinutes())}:${pad(d.getSeconds())}.${pad(d.getMilliseconds(), 3)}`;
  }

  async function copyText(text, button) {
    try {
      await navigator.clipboard.writeText(text);
    } catch {
      const area = el('textarea', { style: 'position:fixed;opacity:0' });
      area.value = text;
      document.body.append(area);
      area.select();
      try { document.execCommand('copy'); } finally { area.remove(); }
    }
    const label = button.textContent;
    button.textContent = 'Copied';
    button.classList.add('copied');
    setTimeout(() => { button.textContent = label; button.classList.remove('copied'); }, 1200);
  }

  async function getJson(url) {
    const response = await fetch(url, { headers: { Accept: 'application/json' } });
    if (!response.ok) throw Object.assign(new Error(response.statusText), { status: response.status });
    return response.json();
  }

  // ---------- SQL highlighting (safe: builds text nodes and spans) ----------

  const SQL_TOKEN = new RegExp(
    "('(?:[^']|'')*')|(\\b(?:select|from|where|group\\s+by|order\\s+by|having|limit|offset|union|all|insert\\s+into|values|update|set|delete|join|left|right|inner|outer|full|cross|on|and|or|not|in|is|null|as|distinct|top|case|when|then|else|end|like|between|exists|asc|desc|returning|output|with|recursive|count|sum|min|max|avg)\\b)|(\\b\\d+(?:\\.\\d+)?\\b)|((?<![:\\w])[@:$]\\w+)",
    'gi');

  function highlightSql(sql) {
    const fragment = document.createDocumentFragment();
    let last = 0;
    for (const match of sql.matchAll(SQL_TOKEN)) {
      if (match.index > last) fragment.append(sql.slice(last, match.index));
      const cls = match[1] ? 'str' : match[2] ? 'kw' : match[3] ? 'num' : 'param';
      fragment.append(el('span', { class: cls, text: match[0] }));
      last = match.index + match[0].length;
    }
    if (last < sql.length) fragment.append(sql.slice(last));
    return fragment;
  }

  // ---------- requests list ----------

  function matches(s) {
    const q = filter.value.trim().toLowerCase();
    if (q && !`${s.method || ''} ${s.path || s.title || ''}`.toLowerCase().includes(q)) return false;
    if (issuesOnly.checked && !(s.findingCount > 0)) return false;
    const f = statusSelect.value;
    if (f === 'all') return true;
    const cls = statusClass(s.statusCode);
    return f === 'errors' ? cls === 's4' || cls === 's5' : cls === f;
  }

  function buildRow(s, isNew) {
    const target = `#/session/${s.id}`;
    const tr = el('tr', {
      class: isNew ? 'fresh' : null,
      dataset: { id: s.id },
      onclick: (e) => { if (!e.target.closest('a')) location.hash = target; },
    });

    const path = (s.path ?? s.title ?? '') || '/';
    tr.append(
      el('td', { class: 'time', text: formatClock(s.startedAt) }),
      el('td', null, badge(s.method || 'SQL', 'method')),
      el('td', { class: 'path', title: path }, el('a', { href: target, text: path })),
      el('td', { class: 'num' }, s.statusCode == null ? badge('…', 'pending') : badge(String(s.statusCode), statusClass(s.statusCode))),
      el('td', { class: 'num', text: s.durationMs == null ? '…' : formatDuration(s.durationMs) }),
      el('td', { class: 'num queries', text: String(s.queryCount) }),
      el('td', null, s.findingCount > 0
        ? el('span', { class: 'badge finding', title: `${s.findingCount} finding${s.findingCount === 1 ? '' : 's'}`, text: `⚠ ${s.findingCount}` })
        : el('span', { class: 'dash', text: '—' })));
    return tr;
  }

  function renderRequests() {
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

  function scheduleRender() {
    if (paused || renderQueued || currentView !== 'requests') return;
    renderQueued = true;
    requestAnimationFrame(renderRequests);
  }

  function upsert(s) {
    sessions.set(s.id, s);
    if (sessions.size > MAX_CLIENT_SESSIONS) {
      const oldest = [...sessions.values()].sort((a, b) => Date.parse(a.startedAt) - Date.parse(b.startedAt))[0];
      sessions.delete(oldest.id);
      seen.delete(oldest.id);
    }
  }

  // ---------- session detail ----------

  function kvList(entries) {
    const dl = el('dl', { class: 'kv' });
    for (const [k, v] of Object.entries(entries)) dl.append(el('dt', { text: k }), el('dd', { text: v }));
    return dl;
  }

  function headersBlock(title, headers) {
    const names = Object.keys(headers || {});
    if (names.length === 0) return null;
    return el('details', { class: 'headers' }, el('summary', { text: `${title} (${names.length})` }), kvList(headers));
  }

  function frameList(frames) {
    return el('pre', { class: 'frames' }, frames.map((f) => {
      const location = f.file ? ` — ${f.file}${f.line ? `:${f.line}` : ''}` : '';
      return el('span', { class: `frame ${f.isApplicationCode ? 'app' : 'fw'}` },
        f.method, location ? el('span', { class: 'loc', text: location }) : null);
    }));
  }

  function exceptionBody(ex) {
    const hasFramework = ex.stackFrames.some((f) => !f.isApplicationCode);
    const holder = el('div');
    holder.append(
      el('div', { class: 'message', text: ex.message }),
      ex.stackFrames.length ? frameList(ex.stackFrames) : el('div', { class: 'muted', text: 'No stack trace (the exception was never thrown).' }));
    if (ex.innerException) {
      holder.append(el('div', { class: 'inner' },
        el('div', { class: 'muted', text: `Inner: ${ex.innerException.exceptionType}` }),
        exceptionBody(ex.innerException)));
    }
    return { node: holder, hasFramework };
  }

  function sqlCard(e, flagged, offset) {
    const card = el('article', { class: `panel event${flagged ? ' flagged' : ''}`, id: `ev-${e.id}` });
    const head = el('div', { class: 'event-head' },
      badge('SQL', 'method'),
      el('span', { class: 'offset', text: `+${formatDuration(offset)}` }),
      el('strong', { text: formatDuration(e.durationMs) }),
      e.rowsAffected != null ? el('span', { class: 'muted', text: `${e.rowsAffected} row${e.rowsAffected === 1 ? '' : 's'}` }) : null,
      e.dbContextType ? el('span', { class: 'muted', text: e.dbContextType }) : null,
      e.failed ? badge('failed', 's5') : null,
      flagged ? badge('⚠ finding', 'finding') : null,
      el('span', { class: 'grow' }),
      el('button', { type: 'button', class: 'small', text: 'Copy SQL', onclick: (ev) => copyText(e.formattedText, ev.currentTarget) }),
      e.parameters.length
        ? el('button', { type: 'button', class: 'small', text: 'Copy with parameters', onclick: (ev) => copyText(e.textWithParameters, ev.currentTarget) })
        : null);
    card.append(head, el('pre', { class: 'sql' }, highlightSql(e.formattedText)));

    if (e.error) card.append(el('div', { class: 'message', text: e.error }));
    if (e.parameters.length) {
      const table = el('dl', { class: 'kv' });
      for (const p of e.parameters) {
        table.append(el('dt', { text: p.name }), el('dd', { text: `${p.value ?? 'NULL'}${p.dbType ? `  (${p.dbType})` : ''}` }));
      }
      card.append(el('details', { class: 'params' }, el('summary', { text: `Parameters (${e.parameters.length})` }), table));
    }
    return card;
  }

  function exceptionCard(e, offset) {
    const { node, hasFramework } = exceptionBody(e);
    const card = el('article', { class: 'panel event hide-fw', id: `ev-${e.id}` });
    card.append(el('div', { class: 'event-head' },
      badge('Exception', 's5'),
      el('span', { class: 'offset', text: `+${formatDuration(offset)}` }),
      el('strong', { class: 'type', text: e.exceptionType }),
      el('span', { class: 'grow' }),
      hasFramework
        ? el('button', {
          type: 'button', class: 'small', text: 'Show framework frames',
          onclick: (ev) => {
            const hidden = card.classList.toggle('hide-fw');
            ev.currentTarget.textContent = hidden ? 'Show framework frames' : 'Hide framework frames';
          },
        })
        : null),
      node);
    return card;
  }

  function requestCard(e) {
    const card = el('article', { class: 'panel event', id: `ev-${e.id}` });
    card.append(el('div', { class: 'event-head' },
      badge(e.method, 'method'),
      el('strong', { class: 'type', text: `${e.path}${e.queryString}` }),
      e.statusCode != null ? badge(String(e.statusCode), statusClass(e.statusCode)) : null,
      el('strong', { text: formatDuration(e.durationMs) })));
    if (e.routeTemplate) card.append(kvList({ Route: e.routeTemplate }));
    card.append(headersBlock('Request headers', e.requestHeaders), headersBlock('Response headers', e.responseHeaders));
    return card;
  }

  function renderDetail(d) {
    const root = $('detail');
    const s = d.summary;
    const started = Date.parse(s.startedAt);
    const flagged = new Set(d.findings.flatMap((f) => f.relatedEventIds));
    const request = d.events.find((e) => e.type === 'request');

    const title = request ? `${request.path}${request.queryString}` : s.title;
    root.replaceChildren(
      el('a', { class: 'back', href: '#/requests', text: '← Requests' }),
      el('section', { class: 'panel detail-head' },
        badge(s.method || 'SQL', 'method'),
        el('h1', { text: title }),
        s.statusCode != null ? badge(String(s.statusCode), statusClass(s.statusCode)) : badge('in flight', 'pending'),
        el('div', { class: 'chips' },
          s.durationMs != null ? el('span', { class: 'chip', text: formatDuration(s.durationMs) }) : null,
          el('span', { class: 'chip', text: `${s.queryCount} ${s.queryCount === 1 ? 'query' : 'queries'}` }),
          s.exceptionCount ? el('span', { class: 'chip bad', text: `${s.exceptionCount} exception${s.exceptionCount === 1 ? '' : 's'}` }) : null,
          s.findingCount ? el('span', { class: 'chip warn', text: `${s.findingCount} finding${s.findingCount === 1 ? '' : 's'}` }) : null,
          el('span', { class: 'chip', text: formatClock(s.startedAt) }))));

    if (d.findings.length) {
      root.append(
        el('h2', { class: 'section', text: 'Findings' }),
        el('div', { class: 'findings' }, d.findings.map((f) => el('button', {
          type: 'button',
          class: `finding-card ${f.severity}`,
          title: f.relatedEventIds.length ? 'Jump to the first related query' : null,
          onclick: () => {
            const target = f.relatedEventIds.length ? $(`ev-${f.relatedEventIds[0]}`) : null;
            if (!target) return;
            target.scrollIntoView({ behavior: 'smooth', block: 'center' });
            target.classList.remove('highlight');
            void target.offsetWidth;
            target.classList.add('highlight');
          },
        }, el('span', { class: 'kind', text: f.kind }), el('span', { class: 'msg', text: f.message })))));
    }

    root.append(el('h2', { class: 'section', text: 'Timeline' }));
    const timeline = el('div', { class: 'timeline' });
    if (request) timeline.append(requestCard(request));
    for (const e of d.events) {
      const offset = Math.max(0, Date.parse(e.timestamp) - started);
      if (e.type === 'sql') timeline.append(sqlCard(e, flagged.has(e.id), offset));
      else if (e.type === 'exception') timeline.append(exceptionCard(e, offset));
    }
    if (!timeline.children.length) timeline.append(el('div', { class: 'panel notice', text: 'Nothing captured for this session yet.' }));
    root.append(timeline);
  }

  async function loadDetail(id) {
    try {
      renderDetail(await getJson(`api/sessions/${id}`));
    } catch (error) {
      $('detail').replaceChildren(
        el('a', { class: 'back', href: '#/requests', text: '← Requests' }),
        el('div', { class: 'panel notice', text: error.status === 404
          ? 'This session is no longer available (it was evicted or cleared).'
          : 'Could not load this session.' }));
    }
  }

  function scheduleDetailReload() {
    clearTimeout(detailTimer);
    detailTimer = setTimeout(() => currentSessionId && loadDetail(currentSessionId), 250);
  }

  // ---------- exceptions ----------

  function renderExceptions(groups) {
    const countPill = $('exception-count');
    countPill.hidden = groups.length === 0;
    countPill.textContent = String(groups.length);

    const root = $('exceptions');
    if (groups.length === 0) {
      root.replaceChildren(el('div', { class: 'panel notice', text: 'No exceptions captured. Great news, or nothing has failed yet.' }));
      return;
    }

    root.replaceChildren(...groups.map((g) => {
      const hasFramework = g.stackFrames.some((f) => !f.isApplicationCode);
      const top = g.topFrame;
      const card = el('article', { class: 'panel group hide-fw event' });
      card.append(
        el('div', { class: 'group-head' },
          el('span', { class: 'count', text: `×${g.count}` }),
          el('span', { class: 'type', text: g.exceptionType }),
          el('span', { class: 'offset', text: `last ${formatClock(g.lastSeen)}` })),
        el('div', { class: 'message', text: g.message }),
        top ? el('div', { class: 'where', text: `${top.method}${top.file ? ` — ${top.file}${top.line ? `:${top.line}` : ''}` : ''}` }) : null,
        el('details', null,
          el('summary', { class: 'muted', text: 'Stack trace and occurrences' }),
          hasFramework
            ? el('button', {
              type: 'button', class: 'small', text: 'Show framework frames',
              onclick: (ev) => {
                const hidden = card.classList.toggle('hide-fw');
                ev.currentTarget.textContent = hidden ? 'Show framework frames' : 'Hide framework frames';
              },
            })
            : null,
          g.stackFrames.length ? frameList(g.stackFrames) : null,
          el('ul', { class: 'occurrences' }, g.occurrences.map((o) => el('li', null,
            `${formatClock(o.timestamp)}  `,
            el('a', { href: `#/session/${o.sessionId}`, text: o.sessionTitle }))))));
      return card;
    }));
  }

  async function loadExceptions() {
    try {
      renderExceptions(await getJson('api/exceptions'));
    } catch {
      $('exceptions').replaceChildren(el('div', { class: 'panel notice', text: 'Could not load exceptions.' }));
    }
  }

  function scheduleExceptionsReload() {
    clearTimeout(exceptionsTimer);
    exceptionsTimer = setTimeout(loadExceptions, 400);
  }

  // ---------- routing ----------

  function show(view) {
    currentView = view;
    for (const name of ['requests', 'detail', 'exceptions']) $(`view-${name}`).hidden = name !== view;
    $('nav-requests').setAttribute('aria-current', view === 'exceptions' ? 'false' : 'page');
    $('nav-exceptions').setAttribute('aria-current', view === 'exceptions' ? 'page' : 'false');
  }

  function route() {
    const hash = location.hash;
    const sessionMatch = /^#\/session\/([0-9a-f-]{36})$/i.exec(hash);
    currentSessionId = null;
    if (sessionMatch) {
      currentSessionId = sessionMatch[1];
      show('detail');
      loadDetail(currentSessionId);
    } else if (hash === '#/exceptions') {
      show('exceptions');
      loadExceptions();
    } else {
      show('requests');
      scheduleRender();
    }
    window.scrollTo(0, 0);
  }

  // ---------- live stream ----------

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
      scheduleRender();
      loadExceptionCountOnly();
    });

    source.addEventListener('update', (e) => {
      const update = JSON.parse(e.data);
      if (update.kind === 'Cleared') {
        sessions.clear();
        seen.clear();
        if (currentView === 'detail') scheduleDetailReload();
      } else if (update.session) {
        upsert(update.session);
        if (currentView === 'detail' && update.sessionId === currentSessionId) scheduleDetailReload();
      }
      if (update.kind === 'SessionCompleted' || update.kind === 'Cleared') {
        if (currentView === 'exceptions') scheduleExceptionsReload();
        else loadExceptionCountOnly();
      }
      scheduleRender();
    });
  }

  let countTimer = null;
  function loadExceptionCountOnly() {
    clearTimeout(countTimer);
    countTimer = setTimeout(async () => {
      try {
        const groups = await getJson('api/exceptions');
        $('exception-count').hidden = groups.length === 0;
        $('exception-count').textContent = String(groups.length);
      } catch { /* the connection indicator reports problems */ }
    }, 400);
  }

  // ---------- wiring ----------

  filter.addEventListener('input', scheduleRender);
  statusSelect.addEventListener('change', scheduleRender);
  issuesOnly.addEventListener('change', scheduleRender);

  pauseButton.addEventListener('click', () => {
    paused = !paused;
    pauseButton.textContent = paused ? 'Resume' : 'Pause';
    if (!paused) scheduleRender();
  });

  $('clear').addEventListener('click', async () => {
    try {
      await fetch('api/clear', { method: 'POST' });
    } catch {
      // The stream reports connection problems; nothing else to do here.
    }
  });

  window.addEventListener('hashchange', route);
  route();
  connect();
})();
