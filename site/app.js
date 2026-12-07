// NovaShield HUD website. Static, no tracking, no third-party scripts.
// The only network call besides GitHub download links is the public release-version lookup (api.github.com).
'use strict';

// ---- every link lives here ----
const LINKS = {
  repo: 'muchkurisrivardhan/NovaShieldHUD',
  releases: 'https://github.com/muchkurisrivardhan/NovaShieldHUD/releases',
  sponsors: 'https://github.com/sponsors/muchkurisrivardhan',
  // Handle confirmed by Vardhan/Guardian (URL returns 200). Empty string would hide it.
  coffee: 'https://buymeacoffee.com/srivardhanmuchuri',
  // Stripe Payment Links. While a value starts with STRIPE_LINK the Stripe option stays hidden.
  stripe: {
    monthly5: 'STRIPE_LINK_MONTHLY_5',
    monthly25: 'STRIPE_LINK_MONTHLY_25',
    monthly100: 'STRIPE_LINK_MONTHLY_100',
    oneTime: 'STRIPE_LINK_ONE_TIME',
  },
};

const LOOKS = ['tactical', 'hud', 'cyberpunk', 'crt', 'mono', 'classic'];
const LOOK_LABELS = { tactical: 'Tactical', hud: 'HUD', cyberpunk: 'Cyber', crt: 'CRT', mono: 'Mono', classic: 'Classic' };

// Each module: t title, g group, d one-liner, img screenshot, b what it does, u how to use it, c what leaves your PC (if anything).
// Every line is checked against the v0.9.7 source; see the claims table in the build handoff.
const MODULES = [
  { t: 'General', g: 'BEACON', d: 'How Beacon starts and where it appears.', img: '01-general',
    b: ['Start Beacon when you sign in (a switch)', 'Check for updates: downloads the installer, verifies its SHA-256 against the release’s SHA256SUMS.txt, then installs', 'Change the launcher key (default Alt+Space) and the talk key (default Alt+M)', 'Choose how many results show and where the bar sits'],
    u: ['Open Settings from the Beacon tray icon (Settings…) and pick the General card.', 'Click the key box and press the new keys to change a shortcut.', 'Press “Check for updates”; if there is a newer release, press Update.'],
    c: 'The update check asks GitHub for the latest release. Nothing else is sent.' },
  { t: 'PC Care', g: 'BEACON', d: 'Scan, clean and speed up this PC. You see everything before it’s removed.', img: '02-pc-care-full',
    b: ['Health score and one-click optimize', 'Junk by kind with sizes: temp files older than a day, Windows internet cache, Chrome, Edge, Brave and Firefox caches, error reports; the Recycle Bin only if you pick it', 'Memory boost that leaves the app you’re in alone', 'Power mode: Efficiency, Balanced or Best performance', 'Startup apps with switches; background apps listed by memory and closed in two clicks', 'Deep clean with admin mode (see the PC Care section for exactly what it deletes)'],
    u: ['Open Settings and pick PC Care (or use Boost / Scan & clean on the deck’s System overview panel).', 'Scan, read the list, tick what you want gone, then clean.', 'For the deep clean, turn on admin mode: Windows asks once, then a helper runs a fixed list of jobs until Beacon closes.'] },
  { t: 'Commands', g: 'BEACON', d: 'Everything Beacon can do: what each command is for, how to call it, and its shortcut.', img: '03-commands',
    b: ['Search every command', 'See how to call it and its shortcut', 'Commands that ask before running are marked'],
    u: ['Settings > Commands: type to filter the list.', 'In the launcher, type the command’s name or a keyword, then press Enter.'] },
  { t: 'Shortcuts', g: 'BEACON', d: 'Give any command its own global shortcut.', img: '04-shortcuts',
    b: ['A shortcut fires the command directly, without opening the launcher', 'Works for commands that don’t need typed input'],
    u: ['Settings > Shortcuts: click a command’s key box, press the keys you want, then Save.', 'Clear the box to remove a shortcut; a cleared one stays cleared.'] },
  { t: 'Custom Commands', g: 'BEACON', d: 'Your own searches, launchers, scripts and shortcuts.', img: '05-custom-commands',
    b: ['Web search, program, PowerShell snippet, or file/folder', 'Keywords and an optional global shortcut', '“Ask before running” and “Let Claude use this command” switches'],
    u: ['Settings > Custom Commands: add one, choose its type, give it keywords.', 'Type a keyword in the launcher to run it.'] },
  { t: 'Search & Index', g: 'BEACON', d: 'What Beacon searches, and how it stays current.', img: '06-search-and-index',
    b: ['Choose folders to index and folders to skip', 'Index rebuilds in the background; the launcher stays usable', 'Instant file results through Everything (voidtools) if you run it'],
    u: ['Settings > Search & Index: add or remove folders, then rebuild.', 'To use Everything, install it with its HTTP server on and enter its port.'] },
  { t: 'Appearance', g: 'BEACON', d: 'Six looks, any accent colour. The whole app follows.', img: '07-appearance',
    b: ['Tactical, HUD, Cyberpunk, Retro CRT, Mono, Classic', 'Any accent colour, with a live preview of the launcher', 'On Save, the launcher, Kai, Filee and Dotline take the new look (Dotline and Filee restart only if the look really changed)', 'Settings itself re-dresses live while you pick', 'Text size slider'],
    u: ['Settings > Appearance: pick a style and an accent; watch the preview.', 'Press Save to apply it everywhere. The deck’s Look corner panel also switches style and accent in one click.'] },
  { t: 'Advanced', g: 'BEACON', d: 'Icons, folders and maintenance.', img: '08-advanced',
    b: ['Site icons fetched straight from each site, not through a favicon service', 'Reuse an open Explorer window, or use another file manager', 'Reset ranking history, or reset everything'],
    u: ['Settings > Advanced. Resetting asks first.'],
    c: 'Site icons are fetched from the sites themselves, so those sites see the request.' },
  { t: 'Dotline', g: 'APPS', d: 'Your life and goals as dots, and a focus timer, on your desktop.', img: '09-dotline-full',
    b: ['Life in dots: weeks, months or years', 'Goals and a focus timer', 'World time-zone dots on a wallpaper map', 'Dotline contains no network code'],
    u: ['Settings > Dotline: tick “Start Dotline with Beacon”.'] },
  { t: 'Filee', g: 'APPS', d: 'Hold Ctrl, drag a file, drop it on a format. Done.', img: '10-filee',
    b: ['270 formats; conversion happens on your PC and files are not uploaded', 'A format ring opens at your cursor while you drag', 'Follows Beacon’s look'],
    u: ['Settings > Filee > Open Filee (or tick “Start Filee with Beacon”).', 'Hold Ctrl, drag a file, drop it on a format in the ring.'],
    c: 'Filee can go online for optional extras only: its preset gallery (while that window is open) and extra converter engines or models you choose to download.' },
  { t: 'Prompt Ring', g: 'APPS', d: 'Turn rough words into a great AI prompt.', img: '11-prompt-ring',
    b: ['Select text in any app and press Ctrl+Alt+P', 'A ring opens at your cursor: Build, Fix, Workflow, Research, Write, Explain, Plan, Clean up', 'A free AI model on your PC rewrites it; missing details become [questions], never invented facts', 'Ctrl+Z undoes the paste'],
    u: ['Settings > Prompt Ring: download a free model once (Qwen 2.5 1.5B or Qwen 3 4B).', 'Select text, press Ctrl+Alt+P, click a style (or press 1–8).'],
    c: 'Runs on the model on your PC. The model file is downloaded once from Hugging Face; your text isn’t sent anywhere.' },
  { t: 'Brain', g: 'AI', d: 'Choose which AI thinks for Nova.', img: '12-brain',
    b: ['On this PC: a free Qwen model, the default', 'Your Claude plan (via Claude Code), your Muse plan (via Muse Code) or your ChatGPT plan (via Codex), if installed and logged in', 'OpenRouter (Authorize in your browser) or your own Claude API key', 'Thinking effort Quick / Balanced / Deep / Max, and Test Brain, which asks a real question and reports the time', 'Three tabs: Pick a model, On this PC, Accounts & keys'],
    u: ['Settings > Brain: choose a model card.', 'Pick the effort, then press Test Brain.', 'Accounts & keys shows each account’s live status.'],
    c: 'Anything you choose other than “On this PC” sends what you ask Nova to that provider. API keys are encrypted for your Windows account.' },
  { t: 'Nova Assistant', g: 'AI', d: 'Press Ctrl+M: Nova appears beside your cursor and listens.', img: '13-nova-assistant-full',
    b: ['Talks back, opens apps and sites, checks your email, drafts replies for you to send', 'Sentinel: asks before anything that can’t be undone or that goes outside your PC, and logs every decision', 'Memory: “remember that…” / “forget…”, encrypted on your PC; “This PC only” memories are never shown to a cloud brain', 'Watchers: morning briefing, reminders, quiet hours', 'MCP: lets agents such as Claude Desktop use Beacon’s tools, asking you once per agent'],
    u: ['Press Ctrl+M, or hold Ctrl+Alt and talk. Ctrl+Alt+N sends Kai away.', 'Settings > Nova Assistant: watchers, memory, activity log, email test.'],
    c: 'Whatever Nova reads or remembers for a question is passed to the brain that answers. With a cloud brain, that goes to the provider.' },
  { t: 'Avatar', g: 'AI', d: 'Meet Kai, your 3D companion.', img: '14-avatar',
    b: ['Follows your cursor; takes your style’s colour and the mood of the chat', 'Hold Ctrl+Alt to talk; tap it to type in a small box', '“What’s this?” Kai screenshots the screen your pointer is on and points at the answer'],
    u: ['Settings > Avatar: size, moods, the talk key (Ctrl+Alt, Right Ctrl, or off), and “Let Kai look at my screen” (on by default).', 'Say “got it” or press Ctrl+Alt+N to clear the pointer overlay.'],
    c: 'Screenshot: taken only when you ask about the screen, sent to the brain that answers, not kept. Claude API, an OpenRouter model that sees images, Claude Code and Codex can look; the on-PC model can’t, so nothing is sent.' },
  { t: 'Drawing', g: 'AI', d: 'Ask Kai to explain, and it draws it for you.', img: '15-drawing',
    b: ['Mind maps, concept maps, timelines, process flows, cycles, hierarchies, comparisons, Venn diagrams, cutaways, 3D illustrations', 'Kai talks you through each step', 'Your own instructions, such as “Explain like I’m 12”, apply to every drawing'],
    u: ['Say “explain…” or “draw…” to Kai.', 'Click for the next step; say “got it”, press Esc or right-click to close.', 'Settings > Drawing: panel position, size, speed, detail, your instructions.'],
    c: 'The question goes to the brain that answers; on a cloud brain that is the provider.' },
  { t: 'Voice', g: 'AI', d: 'Speak instead of typing. Transcribed on your PC.', img: '16-voice',
    b: ['OpenAI’s Whisper runs locally; the audio stays on your PC', 'Nova speaks replies with a Windows voice and can listen for your answer'],
    u: ['Press Alt+M to open the launcher listening, or hold Ctrl+Alt to talk to Kai.', 'Settings > Voice: model and speaking options.'],
    c: 'Audio is never sent. The words it turns into go to the brain that answers; with a cloud brain that is the provider. The Whisper model is downloaded once from Hugging Face.' },
  { t: 'Connectors', g: 'AI', d: 'What Nova can reach for you.', img: '17-connectors-full',
    b: ['Email over IMAP with an app password: Gmail, Yahoo, iCloud and others; read-only', 'Nothing is marked read, moved, deleted or sent; replies open as drafts you send', 'App password encrypted for your Windows account', 'Calendar and Notes: coming soon'],
    u: ['Settings > Connectors: enter your address and an app password, then Test.', 'Ask Nova to check your inbox, read one aloud, or draft a reply.'],
    c: 'Mail is fetched from your mail server. If Nova reads a message for you, its text goes to the brain that answers.' },
  { t: 'Plain English', g: 'AI', d: 'Say whole sentences; Beacon does them.', img: '18-plain-english',
    b: ['“turn the volume to 75% and dim the screen”', '“open youtube and search for lo-fi”', 'Worked out on your PC, no model or key needed', 'Shutting down or deleting waits for a second Enter'],
    u: ['Type or say a sentence in the launcher and press Enter.', 'Start with ? to ask the brain chosen on the Brain page instead.'] },
];

const WHO = [
  ['Students', 'Study faster, understand more.', ['Drawing', 'Prompt Ring', 'Voice', 'Dotline focus timer', 'Filee']],
  ['Gamers', 'More frames, less clutter.', ['PC Care (Boost RAM, Best performance, startup apps)', 'Shortcuts', 'Quiet hours']],
  ['Office & business', 'Fewer clicks, every day.', ['Plain English', 'Custom Commands', 'Filee (to PDF)', 'Nova email', 'Shortcuts']],
  ['Developers', 'A keyboard-first command center.', ['Custom Commands (PowerShell)', 'MCP for Claude Code and Cursor', 'Search & Index with Everything', 'Brain / OpenRouter']],
  ['Creators', 'Convert, find, focus.', ['Filee', 'Search', 'Appearance looks', 'Dotline']],
  ['Voice & text size', 'Talk to your PC.', ['Voice', 'Nova speaking replies', 'Plain English', 'Kai pointing at the screen', 'Text size slider']],
];

const $ = (s, r = document) => r.querySelector(s);
const $$ = (s, r = document) => [...r.querySelectorAll(s)];
const el = (tag, cls, text) => { const e = document.createElement(tag); if (cls) e.className = cls; if (text != null) e.textContent = text; return e; };
const reduced = matchMedia('(prefers-reduced-motion: reduce)').matches;

/* ---------- look switcher ---------- */
function setLook(name, save) {
  if (!LOOKS.includes(name)) name = 'tactical';
  document.documentElement.setAttribute('data-look', name);
  $$('.look-switch .chip').forEach(c => { const on = c.dataset.look === name; c.classList.toggle('on', on); c.setAttribute('aria-pressed', String(on)); });
  if (save) { try { localStorage.setItem('nsh-look', name); } catch (e) { /* storage blocked */ } }
}
function initLooks() {
  let saved = null;
  try { saved = localStorage.getItem('nsh-look'); } catch (e) { /* ignore */ }
  const grid = $('#look-grid');
  const sw = el('div', 'look-switch');
  sw.setAttribute('role', 'group'); sw.setAttribute('aria-label', 'Look switcher');
  for (const n of LOOKS) {
    const b = el('button', 'chip', LOOK_LABELS[n]); b.type = 'button'; b.dataset.look = n; b.setAttribute('aria-pressed', 'false');
    b.addEventListener('click', () => setLook(n, true));
    sw.append(b);
  }
  grid.before(sw);
  for (const n of LOOKS) {
    const c = el('div', 'lk hud-card'); c.setAttribute('data-look', n);
    c.append(el('p', 'hud-tag', '// ' + LOOK_LABELS[n]));
    const bar = el('div', 'bar'); bar.append(el('span', null, '⌕ '), document.createTextNode('open spotify'));
    c.append(bar);
    for (const [i, [a, k]] of [['Spotify', 'APP'], ['Spotify Web Player', 'SITE'], ['spotify-notes.txt', 'FILE']].entries()) {
      const r = el('div', 'row' + (i === 0 ? ' sel' : '')); r.append(el('span', null, a), el('em', null, k)); c.append(r);
    }
    const btn = el('button', 'btn btn-primary btn-sm', 'Try it on this site'); btn.type = 'button';
    btn.addEventListener('click', () => setLook(n, true));
    c.append(btn); grid.append(c);
  }
  setLook(LOOKS.includes(saved) ? saved : 'tactical', false); // only the 6 allowed names are ever applied
}

/* ---------- release version chip ---------- */
function initVersion() {
  fetch(`https://api.github.com/repos/${LINKS.repo}/releases/latest`, { headers: { Accept: 'application/vnd.github+json' }, referrerPolicy: 'no-referrer' })
    .then(r => (r.ok ? r.json() : null))
    .then(rel => {
      const tag = rel && typeof rel.tag_name === 'string' ? rel.tag_name : '';
      if (!/^v?\d+\.\d+\.\d+(-[0-9A-Za-z.]+)?$/.test(tag)) return;
      const v = tag.startsWith('v') ? tag : 'v' + tag;
      $('#rel-chip').textContent = v;
      $('#strip-ver').textContent = '· ' + v;
      $('#foot-ver').textContent = v + ' // ';
    })
    .catch(() => {});
}

/* ---------- nav ---------- */
function initNav() {
  const b = $('#burger'), n = $('#nav-links');
  const close = () => { n.classList.remove('open'); b.setAttribute('aria-expanded', 'false'); };
  b.addEventListener('click', () => { const o = n.classList.toggle('open'); b.setAttribute('aria-expanded', String(o)); });
  $$('a', n).forEach(a => a.addEventListener('click', close));
  document.addEventListener('keydown', e => { if (e.key === 'Escape') close(); });
  const tb = $('#tip-btn'), tw = tb.parentElement;
  tb.addEventListener('click', () => { const o = tw.classList.toggle('open'); tb.setAttribute('aria-expanded', String(o)); });
}

/* ---------- hero typer ---------- */
function initTyper() {
  const t = $('#typer');
  const phrases = ['open spotify', 'turn the volume to 40 and dim the screen', 'convert to pdf', '? explain this chart'];
  if (reduced) { t.textContent = phrases[1]; return; }
  let p = 0, i = 0, del = false;
  const tick = () => {
    const s = phrases[p];
    if (!del) { i++; t.textContent = s.slice(0, i); if (i === s.length) { del = true; return setTimeout(tick, 1600); } return setTimeout(tick, 55); }
    i -= 2; if (i <= 0) { i = 0; del = false; p = (p + 1) % phrases.length; }
    t.textContent = s.slice(0, i); setTimeout(tick, 22);
  };
  tick();
}

/* ---------- Control Deck ---------- */
function initDeck() {
  const track = $('#deck-track'), N = MODULES.length;
  let cur = 0;
  const cards = MODULES.map((m, i) => {
    const c = el('button', 'dcard hud-card'); c.type = 'button';
    c.setAttribute('aria-label', `${m.t}, ${m.g}. Open details`);
    c.append(el('div', 'ic', m.t[0]), el('h3', null, m.t), el('p', null, m.d), el('span', 'grp', m.g));
    c.addEventListener('click', () => { if (dragMoved) return; if (i === cur) openModal(m); else go(i); });
    track.append(c); return c;
  });
  function render() {
    cards.forEach((c, i) => {
      let d = ((i - cur + N + N / 2) % N) - N / 2; // wrap: shortest wrapped distance
      const ad = Math.abs(d);
      c.style.setProperty('--d', String(d)); c.style.setProperty('--ad', String(Math.min(ad, 3)));
      c.classList.toggle('center', d === 0); c.classList.toggle('far', ad > 2.5);
      c.tabIndex = d === 0 ? 0 : -1;
    });
    $('#deck-count').textContent = `MODULE ${String(cur + 1).padStart(2, '0')} / ${N}`;
  }
  function go(i) { cur = ((i % N) + N) % N; render(); }
  $('#deck-prev').addEventListener('click', () => go(cur - 1));
  $('#deck-next').addEventListener('click', () => go(cur + 1));
  const deck = $('#deck');
  deck.addEventListener('keydown', e => { if (e.key === 'ArrowLeft') { go(cur - 1); e.preventDefault(); } if (e.key === 'ArrowRight') { go(cur + 1); e.preventDefault(); } });
  let sx = null, dragMoved = false;
  deck.addEventListener('pointerdown', e => { sx = e.clientX; dragMoved = false; });
  deck.addEventListener('pointermove', e => { if (sx == null) return; const dx = e.clientX - sx; if (Math.abs(dx) > 50) { dragMoved = true; go(cur + (dx < 0 ? 1 : -1)); sx = e.clientX; } });
  const end = () => { sx = null; setTimeout(() => { dragMoved = false; }, 0); };
  deck.addEventListener('pointerup', end); deck.addEventListener('pointercancel', end); deck.addEventListener('pointerleave', end);
  $$('[data-group]').forEach(b => b.addEventListener('click', () => go(MODULES.findIndex(m => m.g === b.dataset.group))));
  render();
}
function openModal(m) {
  const d = $('#modal');
  $('#m-group').textContent = '// ' + m.g;
  $('#m-title').textContent = m.t; $('#m-desc').textContent = m.d;
  const ul = $('#m-list'); ul.textContent = '';
  m.b.forEach(x => ul.append(el('li', null, x)));
  const uu = $('#m-use'); uu.textContent = '';
  (m.u || []).forEach(x => uu.append(el('li', null, x)));
  $('#m-use-wrap').hidden = !(m.u && m.u.length);
  $('#m-find').textContent = `Settings > ${m.t}`;
  const cl = $('#m-cloud'); cl.textContent = m.c ? 'WHAT LEAVES YOUR PC: ' + m.c : 'Runs on your PC. Nothing here is sent anywhere.'; 
  const shot = $('#m-shot'); shot.textContent = '';
  const pic = document.createElement('picture');
  const s = document.createElement('source'); s.srcset = `img/${m.img}.webp`; s.type = 'image/webp';
  const im = document.createElement('img'); im.src = `img/${m.img}.png`; im.alt = `${m.t} page in NovaShield HUD settings`; im.width = 1000; im.height = m.img.endsWith('-full') ? 880 : 722; im.decoding = 'async';
  pic.append(s, im); shot.append(pic);
  d.showModal();
}
function initModal() {
  const d = $('#modal');
  $('#m-close').addEventListener('click', () => d.close());
  d.addEventListener('click', e => { if (e.target === d) d.close(); });
}

/* ---------- PC Care demo ---------- */
function initCare() {
  const seg = $('#seg'); const N = 14;
  for (let i = 0; i < N; i++) seg.append(document.createElement('i'));
  const segs = [...seg.children];
  const fg = $('#g-fg'), num = $('#g-num');
  const fill = n => segs.forEach((s, i) => s.classList.toggle('on', i < n));
  let started = false;
  const start = () => {
    if (started) return; started = true;
    fg.style.strokeDashoffset = String(100 - 74);
    if (reduced) { num.textContent = '74'; fill(N); return; }
    const t0 = performance.now();
    const step = t => { const k = Math.min((t - t0) / 1600, 1); num.textContent = String(Math.round(74 * k)); fill(Math.round(N * k)); if (k < 1) requestAnimationFrame(step); };
    requestAnimationFrame(step);
  };
  const careEl = $('#care');
  const watch = () => { const r = careEl.getBoundingClientRect(); if (r.top < innerHeight * 0.8 && r.bottom > 0) { start(); removeEventListener('scroll', watch); } };
  addEventListener('scroll', watch, { passive: true }); watch();
  $('#clean-btn').addEventListener('click', () => {
    const j = $('#junk-n'); let n = N; const t = setInterval(() => { n--; fill(n); if (n <= 0) { clearInterval(t); j.textContent = 'Cleaned'; } }, reduced ? 0 : 60);
    $('#clean-btn').disabled = true;
  });
}

/* ---------- Who it's for ---------- */
function initWho() {
  const chips = $('#who-chips'), grid = $('#who-grid'), line = $('#who-line');
  const feats = [...new Set(WHO.flatMap(w => w[2]))];
  const items = feats.map(f => { const i = el('div', 'item hud-card'); i.append(el('h3', null, f)); grid.append(i); return [f, i]; });
  grid.classList.add('none');
  let active = null;
  WHO.forEach(([name, tag, list]) => {
    const b = el('button', 'chip', name); b.type = 'button'; b.setAttribute('aria-pressed', 'false');
    b.addEventListener('click', () => {
      active = active === name ? null : name;
      $$('.chip', chips).forEach(c => { const on = c.textContent === active; c.classList.toggle('on', on); c.setAttribute('aria-pressed', String(on)); });
      grid.classList.toggle('none', !active);
      items.forEach(([f, i]) => i.classList.toggle('hl', !!active && list.includes(f)));
      line.textContent = active ? `${name}: ${tag}` : 'Pick one to highlight the features that fit.';
    });
    chips.append(b);
  });
}

/* ---------- Support ---------- */
const isStripe = v => typeof v === 'string' && v.startsWith('https://buy.stripe.com/');
const isHttps = v => { try { return new URL(v).protocol === 'https:'; } catch (e) { return false; } };
function sponsorUrl(kind, amount) {
  const u = new URL(LINKS.sponsors);
  u.searchParams.set('frequency', kind);
  if (amount) u.searchParams.set('amount', String(amount));
  return u.href;
}
const parseAmt = v => { const n = Math.floor(Number(v)); return n >= 1 && n <= 10000 ? n : 0; };

function initSupport() {
  let method = 'github';
  const stripeOn = Object.values(LINKS.stripe).some(isStripe);
  const coffeeOn = isHttps(LINKS.coffee);
  if (stripeOn) $('#paywith').hidden = false;
  const coffeeTab = $('#tab-coffee');
  if (coffeeOn) { coffeeTab.hidden = false; const c = $('#b-coffee'); c.href = LINKS.coffee; }
  else { $('#panel-coffee').remove(); coffeeTab.remove(); }

  function link(a, href) { if (href) { a.href = href; a.hidden = false; a.target = '_blank'; a.rel = 'noopener noreferrer'; } else { a.hidden = true; a.removeAttribute('href'); } }
  let onceAmt = 5;
  function refresh() {
    $$('.sup-btn[data-amount]').forEach(a => {
      link(a, method === 'stripe' ? (isStripe(LINKS.stripe[a.dataset.stripe]) ? LINKS.stripe[a.dataset.stripe] : '') : sponsorUrl('recurring', a.dataset.amount));
    });
    const cm = $('#b-custom-month'), a1 = parseAmt($('#custom-month').value);
    link(cm, method === 'github' && a1 ? sponsorUrl('recurring', a1) : '');
    const o = $('#b-once'); const amt = onceAmt === 'custom' ? parseAmt($('#custom-once').value) : onceAmt;
    link(o, method === 'stripe' ? (isStripe(LINKS.stripe.oneTime) ? LINKS.stripe.oneTime : '') : (amt ? sponsorUrl('one-time', amt) : ''));
    $('#custom-month').closest('.tier').querySelector('p').textContent = method === 'github' ? 'You’ll receive any rewards in the matching tier.' : 'Custom amounts are available through GitHub Sponsors.';
  }
  $$('#paywith [data-method]').forEach(b => b.addEventListener('click', () => {
    method = b.dataset.method;
    $$('#paywith .chip').forEach(c => { const on = c === b; c.classList.toggle('on', on); c.setAttribute('aria-pressed', String(on)); });
    refresh();
  }));
  $('#custom-month').addEventListener('input', refresh);
  $('#custom-once').addEventListener('input', refresh);
  $$('#once-chips .chip').forEach(b => b.addEventListener('click', () => {
    onceAmt = b.dataset.amt === 'custom' ? 'custom' : parseAmt(b.dataset.amt);
    $$('#once-chips .chip').forEach(c => { const on = c === b; c.classList.toggle('on', on); c.setAttribute('aria-pressed', String(on)); });
    $('#once-custom-wrap').hidden = onceAmt !== 'custom';
    refresh();
  }));
  // tabs
  const tabs = $$('.tab');
  const show = t => tabs.forEach(x => {
    const on = x === t; x.setAttribute('aria-selected', String(on)); x.tabIndex = on ? 0 : -1;
    $('#' + x.getAttribute('aria-controls')).hidden = !on;
  });
  tabs.forEach((t, i) => {
    t.addEventListener('click', () => show(t));
    t.addEventListener('keydown', e => {
      if (e.key !== 'ArrowRight' && e.key !== 'ArrowLeft') return;
      const n = tabs[(i + (e.key === 'ArrowRight' ? 1 : -1) + tabs.length) % tabs.length]; show(n); n.focus();
    });
  });
  refresh();

  // supporters wall: names/logos are rendered as text and validated URLs only
  fetch('supporters.json').then(r => (r.ok ? r.json() : [])).then(list => {
    if (!Array.isArray(list) || !list.length) return;
    const ul = $('#wall-list');
    for (const s of list) {
      if (!s || typeof s.name !== 'string') continue;
      const li = el('li'); const a = el('a');
      if (typeof s.url === 'string' && isHttps(s.url)) { a.href = s.url; a.target = '_blank'; a.rel = 'noopener noreferrer'; }
      if (typeof s.logo === 'string' && /^img\/[\w.-]+$/.test(s.logo)) { const im = el('img'); im.src = s.logo; im.alt = ''; im.width = 24; im.height = 24; a.append(im); }
      a.append(document.createTextNode(s.name)); li.append(a); ul.append(li);
    }
    if (ul.children.length) $('#wall-empty').hidden = true;
  }).catch(() => {});
}

/* ---------- scroll reveal ---------- */
function initReveal() {
  if (reduced) return;
  let pending = $$('.pillar .copy, .frame, .tier, .dl-card, .status, .lk, .note, .new');
  pending.forEach(n => n.classList.add('reveal'));
  const check = () => {
    const h = innerHeight;
    pending = pending.filter(n => { const r = n.getBoundingClientRect(); if (r.top < h * 0.92 && r.bottom > 0) { n.classList.add('in'); return false; } return true; });
    if (!pending.length) { removeEventListener('scroll', check); removeEventListener('resize', check); }
  };
  addEventListener('scroll', check, { passive: true }); addEventListener('resize', check);
  check();
}

initLooks(); initVersion(); initNav(); initTyper(); initDeck(); initModal(); initCare(); initWho(); initSupport(); initReveal();
