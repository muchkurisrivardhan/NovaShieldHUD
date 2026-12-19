// NovaShield HUD website. No tracking, no third-party scripts. (Moved out of index.html for the CSP.)
    // ═══════════════════════════════════════════════════════════════
    // Boot Sequence
    // ═══════════════════════════════════════════════════════════════
    document.addEventListener('DOMContentLoaded', () => {
      setTimeout(() => {
        document.getElementById('boot').classList.add('done');
      }, 800);
    });

    // ═══════════════════════════════════════════════════════════════
    // Real-time Clock
    // ═══════════════════════════════════════════════════════════════
    function updateClock() {
      const now = new Date();
      const hours = now.getHours();
      const mins = String(now.getMinutes()).padStart(2, '0');
      const timeStr = `${String(hours % 12 || 12).padStart(2, '0')}:${mins}`;
      document.getElementById('hero-time').textContent = timeStr;
      
      let greeting = 'GOOD MORNING';
      if (hours >= 12 && hours < 17) greeting = 'GOOD AFTERNOON';
      else if (hours >= 17 || hours < 5) greeting = 'GOOD EVENING';
      document.getElementById('hero-greeting').textContent = greeting;
    }
    updateClock();
    setInterval(updateClock, 1000);

    // ═══════════════════════════════════════════════════════════════
    // Mobile Nav Toggle
    // ═══════════════════════════════════════════════════════════════
    const navToggle = document.getElementById('nav-toggle');
    const nav = document.getElementById('nav');
    navToggle?.addEventListener('click', () => {
      nav.classList.toggle('open');
    });

    // ═══════════════════════════════════════════════════════════════
    // Scroll Animations
    // ═══════════════════════════════════════════════════════════════
    const observerOptions = { threshold: 0.1, rootMargin: '0px 0px -40px 0px' };
    const observer = new IntersectionObserver((entries) => {
      entries.forEach(entry => {
        if (entry.isIntersecting) {
          entry.target.classList.add('in-view');
        }
      });
    }, observerOptions);

    document.querySelectorAll('.fade-in, .stagger, .steps').forEach(el => {
      observer.observe(el);
    });

    // ═══════════════════════════════════════════════════════════════
    // Launcher Demo - Typing Effect
    // ═══════════════════════════════════════════════════════════════
    const commands = [
      { text: 'Visual Studio Code' },
      { text: 'focus 25' },
      { text: 'set volume 40' },
      { text: '? plan my week' }
    ];
    let cmdIndex = 0;
    const input = document.getElementById('launcher-input');

    function typeCommand() {
      if (!input) return;
      const cmd = commands[cmdIndex];
      let i = 0;
      input.value = '';
      
      const typing = setInterval(() => {
        if (i < cmd.text.length) {
          input.value += cmd.text[i];
          i++;
        } else {
          clearInterval(typing);
          setTimeout(() => {
            cmdIndex = (cmdIndex + 1) % commands.length;
            setTimeout(typeCommand, 400);
          }, 1800);
        }
      }, 70);
    }

    setTimeout(typeCommand, 1200);

    // ═══════════════════════════════════════════════════════════════
    // Screens — interactive previews. All demo data, nothing leaves the page.
    // SCREENS[id](el) fills el. What visitors type is only ever set as text.
    // ═══════════════════════════════════════════════════════════════
    const SCREENS = (() => {
      const $ = (e, s) => e.querySelector(s), $$ = (e, s) => [...e.querySelectorAll(s)];
      const calm = matchMedia('(prefers-reduced-motion: reduce)').matches;
      // Timers stop by themselves once their screen has been removed.
      const every = (el, ms, fn) => { const t = setInterval(() => el.isConnected ? document.hidden || fn() : clearInterval(t), ms); return t; };
      const shell = (el, title, tag, body, foot = '', cls = '') => {
        el.innerHTML = `<div class="scr"><div class="scr-i"><div class="scr-h"><span>${title}</span><b>${tag}</b></div><div class="scr-b ${cls}">${body}</div><div class="scr-f"><span aria-live="polite">${foot}</span></div></div></div>`;
        const s = $(el, '.scr'), f = $(s, '.scr-f span');
        return { s, q: x => $(s, x), all: x => $$(s, x), say: t => { f.textContent = t; f.style.color = 'var(--accent)'; } };
      };
      const meter = n => `<div class="meter" data-n="${n}">${'<i></i>'.repeat(32)}</div>`;
      const fill = (m, pct) => { const on = Math.round(pct / 100 * 16); [...m.children].forEach((c, i) => c.classList.toggle('f', i % 16 < on)); };
      const tween = (from, to, ms, step, done) => {
        if (calm) { step(to); done && done(); return; }
        const t0 = performance.now();
        const f = t => { const k = Math.min(1, (t - t0) / ms); step(from + (to - from) * (1 - (1 - k) ** 3)); k < 1 ? requestAnimationFrame(f) : done && done(); };
        requestAnimationFrame(f);
      };
      const press = (node, fn) => { node.addEventListener('click', fn); node.addEventListener('keydown', e => { if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); fn(); } }); };
      const row = (text, tag, btn = true) => {
        const r = document.createElement(btn ? 'button' : 'div'); r.className = 'it'; if (btn) r.type = 'button';
        const a = document.createElement('span'), b = document.createElement('em'); a.textContent = text; b.textContent = tag; r.append(a, b); return r;
      };
      const wedges = labels => {
        const n = labels.length, p = (r, a) => [100 + r * Math.sin(a), 100 - r * Math.cos(a)].map(v => v.toFixed(1)).join(' ');
        return labels.map((l, i) => {
          const a = (i - .5) * 2 * Math.PI / n, b = (i + .5) * 2 * Math.PI / n, [x, y] = p(70, (a + b) / 2).split(' ');
          return `<g class="wedge" role="button" tabindex="0" aria-label="${l}" data-l="${l}"><path d="M${p(98, a)}A98 98 0 0 1 ${p(98, b)}L${p(40, b)}A40 40 0 0 0 ${p(40, a)}Z"/><text x="${x}" y="${y}">${l}</text></g>`;
        }).join('');
      };
      const pick = (nodes, on) => nodes.forEach(n => n.classList.toggle('on', n === on));

      // + - * / % ( ) and decimals, parsed by hand. Returns null if it isn't a sum.
      function calc(src) {
        const s = src.replace(/[×x]/g, '*').replace(/÷/g, '/').replace(/[\s,]/g, '');
        if (!/^[\d.+\-*/()%]+$/.test(s)) return null;
        let i = 0;
        const atom = () => {
          if (s[i] === '-') { i++; return -atom(); }
          let v;
          if (s[i] === '(') { i++; v = sum(); if (s[i++] !== ')') throw 0; }
          else { const m = /^(\d+\.?\d*|\.\d+)/.exec(s.slice(i)); if (!m) throw 0; i += m[0].length; v = +m[0]; }
          while (s[i] === '%') { i++; v /= 100; }
          return v;
        };
        const prod = () => { let v = atom(); while (s[i] === '*' || s[i] === '/') v = s[i++] === '*' ? v * atom() : v / atom(); return v; };
        const sum = () => { let v = prod(); while (s[i] === '+' || s[i] === '-') v = s[i++] === '+' ? v + prod() : v - prod(); return v; };
        try { const v = sum(); return i === s.length && Number.isFinite(v) ? +v.toFixed(8) : null; } catch { return null; }
      }
      const cap = s => s.charAt(0).toUpperCase() + s.slice(1);
      function steps(q) {
        const s = q.toLowerCase(), out = []; let m;
        if (m = s.match(/volume\D*(\d{1,3})/)) out.push(`Set volume to ${Math.min(100, m[1])}%`);
        if (/\bmute\b/.test(s)) out.push('Mute sound');
        if (/\bdim\b/.test(s)) out.push('Dim the screen');
        if (m = s.match(/brightness\D*(\d{1,3})/)) out.push(`Set brightness to ${Math.min(100, m[1])}%`);
        if (m = s.match(/(?:timer\D*(\d+)|(\d+)\s*min\w*\s*timer)/)) out.push(`Start a ${m[1] || m[2]} minute timer`);
        if (/close all/.test(s)) out.push('Close all apps');
        if (/shut ?down/.test(s)) out.push('Shut down (asks first)');
        if (/\block\b/.test(s)) out.push('Lock this PC');
        for (const o of s.matchAll(/\bopen ([\w ]+?)(?= and |,|$)/g)) out.push(`Open ${cap(o[1].trim())}`);
        return out;
      }
      const THINGS = [['Spotify', 'APP'], ['Visual Studio Code', 'APP'], ['Microsoft Edge', 'APP'], ['File Explorer', 'APP'], ['Terminal', 'APP'], ['resume_final.docx', 'FILE'], ['spotify playlist.txt', 'FILE'], ['budget 2026.xlsx', 'FILE'], ['trip.jpg', 'FILE'], ['Downloads', 'FOLDER'], ['Projects', 'FOLDER'], ['youtube.com', 'SITE'], ['github.com', 'SITE']];
      const find = q => { q = q.toLowerCase().trim(); return THINGS.filter(t => t[0].toLowerCase().includes(q)).sort((a, b) => a[0].toLowerCase().indexOf(q) - b[0].toLowerCase().indexOf(q)); };

      const kaiSVG = `<svg viewBox="0 0 120 120" aria-hidden="true"><ellipse cx="60" cy="108" rx="34" ry="6" fill="none" stroke="var(--accent)" stroke-width="2" opacity=".6"/><path d="M38 94q22-16 44 0l4 12H34z" fill="var(--panel-top)" stroke="var(--border)"/><circle cx="60" cy="98" r="4" fill="var(--accent)"/><path d="M22 52a38 38 0 0 1 76 0" fill="none" stroke="var(--border)" stroke-width="5"/><rect x="26" y="24" width="68" height="60" rx="26" fill="var(--panel-top)" stroke="var(--border)" stroke-width="2"/><rect x="34" y="40" width="52" height="30" rx="14" fill="var(--page-deep)"/><g class="eyes" fill="var(--accent)"><rect x="44" y="48" width="8" height="13" rx="4"/><rect x="68" y="48" width="8" height="13" rx="4"/></g><rect x="15" y="46" width="13" height="24" rx="6" fill="var(--accent)"/><rect x="92" y="46" width="13" height="24" rx="6" fill="var(--accent)"/></svg>`;
      const watch = (s) => s.addEventListener('pointermove', e => { const k = $(s, '.eyes'), r = k.ownerSVGElement.getBoundingClientRect(); const x = Math.max(-1, Math.min(1, (e.clientX - r.x - r.width / 2) / 120)), y = Math.max(-1, Math.min(1, (e.clientY - r.y - r.height / 2) / 120)); k.setAttribute('transform', `translate(${x * 8} ${y * 5})`); });
      const type = (node, text, done) => {
        node.textContent = ''; if (calm) { node.textContent = text; done && done(); return; }
        let i = 0; const t = setInterval(() => { if (!node.isConnected) return clearInterval(t); node.textContent = text.slice(0, i += 2); node.parentNode.scrollTop = 1e6; if (i >= text.length) { clearInterval(t); done && done(); } }, 22);
      };
      function chat(s, qa) {
        const log = $(s, '.log'), btns = $$(s, '[data-ask]');
        btns.forEach(b => b.onclick = () => {
          const [q, a] = qa[b.dataset.ask], me = document.createElement('div'), ai = document.createElement('div');
          me.className = 'bub me'; me.textContent = q; ai.className = 'bub ai'; log.replaceChildren(me, ai);
          btns.forEach(x => x.disabled = true); type(ai, a, () => btns.forEach(x => x.disabled = false));
        });
      }
      const asks = qa => `<div class="chips">${qa.map((x, i) => `<button type="button" class="b" data-ask="${i}">${x[2]}</button>`).join('')}</div>`;
      const toggle = (s, fn) => $$(s, '.sw').forEach(b => b.onclick = () => { const on = b.getAttribute('aria-checked') !== 'true'; b.setAttribute('aria-checked', on); fn && fn(b, on); });
      const sw = (label, on) => `<div class="line"><span class="grow">${label}</span><button type="button" class="sw" role="switch" aria-checked="${on}" aria-label="${label}"></button></div>`;

      const MAP = ["6ui9ca44zk","13bj979h2ltr","13er9k63qd4v","182ndz4x094","m602qltigw","b2pincvds0","b1jfe99dts","b1jf7wrnuo","5a720lurk0","22tyu51r0g","vymup651c","68lol38cg","2q9qchvy8","30qposnwg","32hulwge8","33df3p8ww","1j8zgd0n4","r6rk71kw","1gm7ojrvk","1gm7c2a5s","1d3vox5y8","163bqi51c","s27to3cw","z2rs3474"];
      const land = () => MAP.map((r, j) => { let n = 0n; for (const c of r) n = n * 36n + BigInt(parseInt(c, 36)); return [...n.toString(2).padStart(58, '0')].map((b, i) => b === '1' ? `M${i * 10 + 2} ${j * 10 + 5}h6` : '').join(''); }).join('');
      const CITIES = [['San Francisco', 'America/Los_Angeles', -122, 37.8], ['New York', 'America/New_York', -74, 40.7], ['London', 'Europe/London', 0, 51.5], ['Hyderabad', 'Asia/Kolkata', 78.5, 17.4], ['Tokyo', 'Asia/Tokyo', 139.7, 35.7]];
      const LOOKS = [['tactical', 'Tactical', '#F0A030', '#17181A'], ['hud', 'HUD', '#00D4FF', '#0A1628'], ['cyberpunk', 'Cyber', '#FF00FF', '#12001A'], ['crt', 'CRT', '#33FF33', '#0A0F0A'], ['mono', 'Mono', '#FFFFFF', '#17181A'], ['classic', 'Classic', '#4A9EFF', '#1A1E24']];

      return {
        1(el) { // Plain English
          const u = shell(el, 'SAY IT IN A SENTENCE', 'ON THIS PC', `<input class="q" aria-label="Type an instruction" value="turn the volume to 40 and dim the screen"><div class="list"></div><div class="chips"><button type="button" class="b" data-v="open spotify and mute">Music</button><button type="button" class="b" data-v="close all apps and shut down">Bedtime</button><button type="button" class="b go">Run</button></div>`, 'Edit the sentence, press Enter', 'top');
          const i = u.q('.q'), l = u.q('.list');
          const draw = () => { const s = steps(i.value); l.replaceChildren(...(s.length ? s.slice(0, 4).map((t, n) => row(t, 'STEP ' + (n + 1), false)) : [row('Try: open spotify and mute', '', false)])); return s; };
          i.oninput = draw; draw();
          u.all('[data-v]').forEach(b => b.onclick = () => { i.value = b.dataset.v; draw(); });
          const run = u.q('.go').onclick = () => { const s = draw(); $$(l, '.it').forEach((r, n) => setTimeout(() => { r.classList.add('on'); if (s.length) $(r, 'em').textContent = 'DONE'; }, n * 250)); if (s.length) u.say(`${s.length} step${s.length > 1 ? 's' : ''} done (demo)`); };
          i.onkeydown = e => { if (e.key === 'Enter') run(); };
        },
        2(el) { // Apps & Files
          const u = shell(el, 'FIND ANYTHING', 'ALT+SPACE', `<input class="q" aria-label="Search apps and files" value="spot"><div class="list"></div><div class="chips"><button type="button" class="b" data-v=".com">Sites</button><button type="button" class="b" data-v="resume">Resume</button><button type="button" class="b" data-v="">All</button></div>`, 'Type to search, click to open', 'top');
          const i = u.q('.q'), l = u.q('.list');
          const draw = () => { const f = find(i.value).slice(0, 4); l.replaceChildren(...f.map((t, n) => { const r = row(t[0], t[1]); if (!n) r.classList.add('on'); r.onclick = () => { pick($$(l, '.it'), r); u.say(`Opened ${t[0]} (demo)`); }; return r; })); if (!f.length) l.replaceChildren(row('Nothing here. Try "res" or "git"', '', false)); };
          i.oninput = draw; draw(); i.onkeydown = e => { if (e.key === 'Enter') $(l, 'button')?.click(); };
          u.all('[data-v]').forEach(b => b.onclick = () => { i.value = b.dataset.v; draw(); });
        },
        3(el) { // System Commands
          const u = shell(el, 'SYSTEM CONTROLS', 'LIVE', `
            <div class="line"><span data-u="8">Volume</span><input type="range" aria-label="Volume" value="40" data-k="Volume"><b class="num am" data-u="9">40</b></div>
            <div class="line"><span data-u="8">Brightness</span><input type="range" aria-label="Brightness" value="80" data-k="Brightness"><b class="num am" data-u="9">80</b></div>
            <div class="chips"><button type="button" class="b">Mute</button><button type="button" class="b">Lock</button><button type="button" class="b">Snap left</button><button type="button" class="b">Sleep</button></div>`, 'Drag a slider');
          u.all('input').forEach(r => r.oninput = () => { r.nextElementSibling.textContent = r.value; if (r.dataset.k === 'Brightness') u.q('.scr-i').style.opacity = .45 + r.value / 180; u.say(`${r.dataset.k} set to ${r.value}%`); });
          u.all('.b').forEach(b => b.onclick = () => { if (b.textContent === 'Mute') { const v = u.q('input'); v.value = 0; v.oninput(); } u.say(`${b.textContent} (demo)`); });
        },
        4(el) { // Calculator
          const u = shell(el, 'CALCULATOR', 'INLINE', `<input class="q" inputmode="text" aria-label="Type a sum" value="248 * 12 + 96"><div class="num xl am" data-u="10" aria-live="polite"></div><div class="chips small"><button type="button" class="b" data-v="1299 * 15%">15% of 1299</button><button type="button" class="b" data-v="(18 + 24) / 7">Brackets</button></div><div class="big keys">${[...'789/(456*)123-%0.+C'].map(k => `<button type="button" class="b" data-k="${k}">${k}</button>`).join('')}</div>`, 'Enter copies the answer');
          const i = u.q('.q'), o = u.q('.xl'), draw = () => { const v = calc(i.value); o.textContent = v === null ? '…' : '= ' + v.toLocaleString('en-US', { maximumFractionDigits: 8 }); };
          i.oninput = draw; draw(); i.onkeydown = e => { if (e.key === 'Enter' && calc(i.value) !== null) u.say(`Copied ${calc(i.value)} (demo)`); };
          u.all('[data-v]').forEach(b => b.onclick = () => { i.value = b.dataset.v; draw(); });
          u.all('[data-k]').forEach(b => b.onclick = () => { i.value = b.dataset.k === 'C' ? '' : i.value + b.dataset.k; draw(); });
        },
        5(el) { // Focus Timer
          const dots = Array.from({ length: 60 }, (_, i) => { const a = i * Math.PI / 30; return `<circle cx="${(100 + 90 * Math.sin(a)).toFixed(1)}" cy="${(100 - 90 * Math.cos(a)).toFixed(1)}" r="3.4"/>`; }).join('');
          const u = shell(el, 'DOTLINE // FOCUS', 'DEMO 60X', `<div class="sq"><svg viewBox="0 0 200 200" role="img" aria-label="Focus dial"><g class="dial">${dots}</g><text x="100" y="104" text-anchor="middle" dominant-baseline="central" data-u="11">25:00</text></svg></div><div class="grow col"><div class="chips">${[15, 25, 50, 90].map(m => `<button type="button" class="b${m === 25 ? ' on' : ''}" data-m="${m}">${m}</button>`).join('')}</div><button type="button" class="b go">Start</button></div>`, 'Pick minutes, press start', 'row');
          let total = 1500, left = 1500, run = false; const go = u.q('.go'), cs = u.all('.dial circle'), t = u.q('text');
          const draw = () => { t.textContent = `${String(Math.floor(left / 60)).padStart(2, '0')}:${String(left % 60).padStart(2, '0')}`; const on = Math.ceil(left / total * 60); cs.forEach((c, i) => c.style.fill = i < on ? 'var(--accent)' : 'var(--border)'); };
          draw();
          every(el, 200, () => { if (!run) return; left = Math.max(0, left - 12); if (!left) { run = false; go.textContent = 'Again'; u.say('Session done. Logged.'); } draw(); });
          go.onclick = () => { if (!left) left = total; run = !run; go.textContent = run ? 'Pause' : 'Resume'; u.say(run ? 'Focus running, sped up 60x' : 'Paused'); };
          u.all('[data-m]').forEach(b => b.onclick = () => { pick(u.all('[data-m]'), b); total = left = b.dataset.m * 60; run = false; go.textContent = 'Start'; draw(); });
        },
        6(el) { // Reminders
          const u = shell(el, 'TIMERS & REMINDERS', 'SAVED', `<input class="q" aria-label="Add a reminder" value="remind me at 6 pm to stretch"><div class="log"></div>`, 'Enter adds it, click to finish', 'top');
          const i = u.q('.q'), l = u.q('.log');
          const add = (t, w) => { const r = row(t, w); r.onclick = () => { r.classList.toggle('done'); u.say(r.classList.contains('done') ? 'Done' : 'Back on the list'); }; l.prepend(r); };
          add('Submit report', '9 AM'); add('Tea timer', '5 MIN'); add('Call mom', '5 PM');
          i.onkeydown = e => {
            if (e.key !== 'Enter' || !i.value.trim()) return;
            const s = i.value, at = s.match(/\bat (\d{1,2}(?::\d\d)? ?(?:am|pm)?)/i), inn = s.match(/(\d+) ?(min|hour|h|m)\w*/i);
            const what = s.replace(/remind me|timer|\bat \d{1,2}(?::\d\d)? ?(?:am|pm)?|\b(in )?\d+ ?(min|hour|h|m)\w*/gi, '').replace(/^\s*(to|for)\s+/i, '').trim();
            add(cap(what || 'Timer'), at ? at[1].trim().toUpperCase() : inn ? `${inn[1]} ${/^h/i.test(inn[2]) ? 'HR' : 'MIN'}` : 'TODAY'); i.value = ''; i.placeholder = 'timer 10 min'; u.say('Reminder added (demo)');
          };
        },
        7(el) { // Voice Input
          const said = ['open spotify and set the volume to 30', 'remind me at 5 pm to call mom', 'find my resume', 'start a 25 minute timer']; let n = 0, on = false, t0 = 0;
          const u = shell(el, 'WHISPER', 'ON THIS PC', `<div class="wave" aria-hidden="true">${'<i></i>'.repeat(25)}</div><div class="heard" data-u="12">Hold the button and talk</div><button type="button" class="b go" data-u="13">Hold to talk</button>`, 'Demo: your mic stays off');
          const b = u.q('.go'), h = u.q('.heard'), w = u.all('.wave i');
          every(el, 90, () => { if (on) w.forEach((x, i) => x.style.transform = `scaleY(${(.15 + Math.random() * .85 * Math.sin((i + 1) / 26 * Math.PI)).toFixed(2)})`); });
          const start = () => { if (on) return; on = true; t0 = Date.now(); b.textContent = 'Let go to send'; h.textContent = 'Listening…'; };
          const stop = () => { if (!on) return; setTimeout(() => { on = false; w.forEach(x => x.style.transform = ''); b.textContent = 'Hold to talk'; type(h, `"${said[n++ % said.length]}"`, () => u.say('Heard on this PC (demo)')); }, Math.max(0, 900 - (Date.now() - t0))); };
          b.onpointerdown = e => { b.setPointerCapture(e.pointerId); start(); }; b.onpointerup = b.onpointercancel = stop; b.oncontextmenu = e => e.preventDefault(); b.style.touchAction = 'none';
          b.onkeydown = e => { if (e.key === ' ' || e.key === 'Enter') { e.preventDefault(); start(); } }; b.onkeyup = stop; b.onblur = stop;
        },
        8(el) { // PC Health
          const D = { CPU: [19, 'Edge is using the most: 6%'], MEMORY: [71, 'VS Code 1.8 GB, Edge 1.2 GB'], STORAGE: [57, '218 GB free on C:'] };
          const u = shell(el, 'SYSTEM OVERVIEW', 'SYS_01', Object.keys(D).map(k => `<button type="button" class="it" data-k="${k}"><span data-u="14">${k}</span>${meter(k)}<em data-u="15"></em></button>`).join(''), 'Click a meter for details');
          const draw = () => u.all('[data-k]').forEach(b => { const v = D[b.dataset.k][0]; fill($(b, '.meter'), v); $(b, 'em').textContent = Math.round(v) + '%'; }); draw();
          if (!calm) every(el, 1200, () => { D.CPU[0] = Math.max(6, Math.min(64, D.CPU[0] + (Math.random() - .5) * 22)); D.MEMORY[0] = Math.max(66, Math.min(78, D.MEMORY[0] + (Math.random() - .5) * 4)); draw(); });
          u.all('[data-k]').forEach(b => b.onclick = () => { pick(u.all('[data-k]'), b); u.say(D[b.dataset.k][1]); });
        },
        9(el) { // RAM Boost
          const u = shell(el, 'MEMORY & SPEED', '16 GB', `<div class="line"><b class="num xl am">89%</b><span class="mu grow">memory in use</span></div>${meter('r')}<div class="chips"><button type="button" class="b go">Boost RAM</button><button type="button" class="b rs">Reset</button></div>`, 'Press boost');
          u.q('.meter').style.flex = 'none';
          const v = u.q('.xl'), m = u.q('.meter'), go = u.q('.go'), set = x => { v.textContent = Math.round(x) + '%'; fill(m, x); }; set(89);
          go.onclick = () => { go.disabled = true; go.textContent = 'Boosting…'; tween(89, 64, 1400, set, () => { go.textContent = 'Boosted'; u.say('Freed 4.0 GB of memory'); }); };
          u.q('.rs').onclick = () => { if (go.textContent === 'Boosting…') return; set(89); go.disabled = false; go.textContent = 'Boost RAM'; u.say('Ready'); };
        },
        10(el) { // Junk Cleaner
          const J = [['Temp files', 84], ['Chrome cache', 52], ['Edge cache', 21]];
          const u = shell(el, 'JUNK FILES', 'YOU PICK', `${J.map((j, i) => `<label class="it"><input type="checkbox" checked data-i="${i}"><span>${j[0]}</span><em>${j[1]} MB</em></label>`).join('')}<div class="line"><button type="button" class="b go">Clean</button><button type="button" class="b rs">Scan again</button></div>`, 'Untick anything you want to keep');
          const go = u.q('.go'), cs = u.all('input'), sum = () => cs.reduce((a, c) => a + (c.checked && !c.disabled ? J[c.dataset.i][1] : 0), 0);
          const draw = () => { const n = sum(); go.textContent = `Clean ${n} MB`; go.disabled = !n; }; draw(); cs.forEach(c => c.onchange = draw);
          go.onclick = () => { const n = sum(); cs.filter(c => c.checked && !c.disabled).forEach(c => { c.disabled = true; c.closest('.it').classList.add('done'); $(c.closest('.it'), 'em').textContent = 'CLEAN'; }); draw(); u.say(`Freed ${n} MB (demo)`); };
          u.q('.rs').onclick = () => { cs.forEach(c => { c.disabled = false; c.checked = true; c.closest('.it').classList.remove('done'); $(c.closest('.it'), 'em').textContent = J[c.dataset.i][1] + ' MB'; }); draw(); u.say('Found 157 MB'); };
        },
        11(el) { // Filee
          const u = shell(el, 'FILEE // CONVERT', 'OFFLINE', `<div class="sq"><svg viewBox="0 0 200 200">${wedges(['PNG', 'PDF', 'WEBP', 'JPG', 'GIF', 'BMP'])}<circle cx="100" cy="100" r="36" fill="var(--page-deep)" stroke="var(--accent)" stroke-width="2"/><text x="100" y="100" text-anchor="middle" dominant-baseline="central" data-u="16">trip.heic</text></svg></div><div class="grow col"><b class="out">trip.heic</b><div class="bar"><i></i></div><span class="mu st">Pick a format</span></div>`, '270 formats, nothing uploaded', 'row');
          let busy = false;
          u.all('.wedge').forEach(w => press(w, () => { if (busy) return; busy = true; pick(u.all('.wedge'), w); const f = w.dataset.l.toLowerCase(); u.q('.st').textContent = 'Converting…'; tween(0, 1, 900, k => u.q('.bar i').style.transform = `scaleX(${k})`, () => { busy = false; u.q('.out').textContent = 'trip.' + f; u.q('.st').textContent = 'Ready'; u.say(`Converted to ${w.dataset.l} (demo)`); }); }));
        },
        12(el) { // Nova AI
          const qa = [['Explain RAM simply', 'RAM is your desk. The bigger it is, the more you can work on at once without getting up.', 'Explain RAM'], ['Plan my study hour', '25 min reading, 5 min break, 25 min practice questions, 5 min review.', 'Plan an hour'], ['Is this private?', 'Yes. I run on this PC, so this chat never leaves it.', 'Private?']];
          const u = shell(el, 'NOVA', 'ON THIS PC', `<div class="log"><div class="bub ai">Hi, I'm Nova. Ask me something.</div></div>${asks(qa)}`, 'Sample answers'); chat(u.s, qa);
        },
        13(el) { // Kai (Claude)
          const qa = [["What's this error?", 'Port 3000 is already in use. Close the other server, or start this one on 3001.', 'This error?'], ['Make it shorter', 'Done: "Running 10 min late, sorry. Start without me."', 'Shorten it'], ['Who answers this?', 'Claude does, with your own key. Your question goes to Anthropic.', 'Who answers?']];
          const u = shell(el, 'KAI', 'CLAUDE, YOUR KEY', `<div class="line grow" data-u="17"><div data-u="18">${kaiSVG}</div><div class="log"><div class="bub ai">Move your pointer. I'm watching.</div></div></div>${asks(qa)}`, 'Sample answers'); chat(u.s, qa); watch(u.s);
        },
        14(el) { // Prompt Ring
          const W = 'a website for my shop', R = { Build: 'Build a one-page site for my shop: hours, map, photos, contact. Works on phones.', Fix: 'My shop site is broken. Find the cause, explain it, then fix only that.', Workflow: 'Step by step: collect photos, write copy, build, test on a phone, publish.', Research: 'Compare 3 ways to build a small shop site by cost, time and upkeep.', Write: 'Write friendly homepage copy for my shop. Under 80 words.', Explain: 'Explain what a shop website needs, for someone who has never made one.', Plan: 'Plan my shop website: goals, pages, deadline, and what I need first.', Tidy: 'A website for my shop.' };
          const u = shell(el, 'PROMPT RING', 'CTRL+ALT+P', `<div class="sq"><svg viewBox="0 0 200 200">${wedges(Object.keys(R))}<circle cx="100" cy="100" r="36" fill="var(--page-deep)" stroke="var(--accent)" stroke-width="2"/><text x="100" y="100" text-anchor="middle" dominant-baseline="central" data-u="19">REWRITE</text></svg></div><div class="log" data-u="20"><div class="bub out"></div><button type="button" class="b rs" data-u="21" disabled>Undo</button></div>`, 'Pick a slice', 'row');
          const o = u.q('.out'), rs = u.q('.rs'); o.textContent = W;
          u.all('.wedge').forEach(w => press(w, () => { pick(u.all('.wedge'), w); o.classList.add('ai'); o.textContent = R[w.dataset.l]; rs.disabled = false; u.say(`Rewritten as ${w.dataset.l}`); }));
          rs.onclick = () => { o.textContent = W; o.classList.remove('ai'); rs.disabled = true; pick(u.all('.wedge')); u.say('Your words are back'); };
        },
        15(el) { // Dotline
          const u = shell(el, 'DOTLINE // LIFE', '70 YR SPAN', `<div class="dots" aria-hidden="true">${'<i></i>'.repeat(70)}</div><div class="grow col"><b class="num xl am pc"></b><span class="mu lf"></span><label class="col" data-u="22"><span>Age <b class="am ag"></b></span><input type="range" min="1" max="69" value="30" aria-label="Age"></label></div>`, 'One dot is one year. Drag the age.', 'row');
          const r = u.q('input'), ds = u.all('.dots i'), draw = () => { const a = +r.value; ds.forEach((d, i) => d.className = i < a ? 'l' : i === a ? 'n' : ''); u.q('.pc').textContent = (a / 70 * 100).toFixed(1) + '%'; u.q('.lf').textContent = `${70 - a} years left`; u.q('.ag').textContent = a; }; r.oninput = draw; draw();
        },
        16(el) { // Time Zones
          const u = shell(el, 'WALLPAPER ZONES', 'REAL TIME', `<svg class="grow" viewBox="0 0 580 240" data-u="23"><path d="${land()}" stroke="var(--text-muted)" stroke-width="6" opacity=".38"/>${CITIES.map((c, i) => `<g class="city" role="button" tabindex="0" aria-label="${c[0]}" data-i="${i}" transform="translate(${((c[2] + 170) / 350 * 580).toFixed(0)} ${((76 - c[3]) / 130 * 240).toFixed(0)})"><circle r="30" fill="transparent"/><circle class="r" r="16"/><circle class="d" r="9"/></g>`).join('')}</svg><div class="clock"><b class="num tm" data-u="24"></b><b class="am ct" data-u="25"></b><span class="mu of" data-u="26"></span></div>`, 'Click a city');
          let c = 3;
          const draw = () => { const d = new Date(), z = { timeZone: CITIES[c][1] }, h = Math.round((new Date(d.toLocaleString('en-US', z)) - new Date(d.toLocaleString('en-US'))) / 18e5) / 2; u.q('.tm').textContent = d.toLocaleTimeString('en-US', { ...z, hour: 'numeric', minute: '2-digit' }); u.q('.ct').textContent = CITIES[c][0]; u.q('.of').textContent = h ? `${h > 0 ? '+' : '−'}${Math.abs(h)} h` : 'Your time'; pick(u.all('.city'), u.all('.city')[c]); };
          u.all('.city').forEach(g => press(g, () => { c = +g.dataset.i; draw(); })); draw(); every(el, 5000, draw);
        },
        17(el) { // Theme Engine: re-skins the real page
          const u = shell(el, 'LOOK // STYLE_03', 'LIVE', `<div class="looks">${LOOKS.map(l => `<button type="button" data-t="${l[0]}" data-c="${l[2]}" data-k="${l[3]}">${l[1]}</button>`).join('')}</div>`, 'Click one: the whole site changes');
          u.all('[data-t]').forEach(b => { b.style.setProperty('--c', b.dataset.c); b.style.setProperty('--k', b.dataset.k); });
          const sync = () => u.all('[data-t]').forEach(b => b.classList.toggle('on', b.dataset.t === (document.documentElement.dataset.theme || 'tactical'))); sync();
          new MutationObserver(sync).observe(document.documentElement, { attributeFilter: ['data-theme'] });
          u.all('[data-t]').forEach(b => b.onclick = () => document.querySelector(`.theme-card[data-theme="${b.dataset.t}"]`)?.click());
        },
        18(el) { // Settings
          const u = shell(el, 'QUICK TOGGLES', 'QA_02', sw('Start Beacon when I sign in', true) + sw('Start Dotline with Beacon', true) + sw("Nova's watchers", true) + sw('Let AI agents use Beacon', false), 'Flip a switch');
          toggle(u.s, (b, on) => u.say(`${b.getAttribute('aria-label')}: ${on ? 'on' : 'off'}`));
        },

        launcher(el) {
          const u = shell(el, 'BEACON // COMMAND', 'ALT+SPACE', `<input class="q" data-u="27" aria-label="Try the Beacon launcher" placeholder="Type an app, a sum or a sentence"><div class="log list" data-u="22"></div><div class="chips">${['open spotify and mute', '1299 * 15%', 'resume', '? plan my week'].map((t, i) => `<button type="button" class="b${i > 1 ? ' big' : ''}" data-v="${t}" data-u="28">${t}</button>`).join('')}</div>`, 'Try it: arrow keys move, Enter runs', 'top');
          const i = u.q('.q'), l = u.q('.list'); let sel = 0;
          const mark = () => { const r = $$(l, '.it'); pick(r, r[sel]); r[sel]?.scrollIntoView && (l.scrollTop = Math.max(0, r[sel].offsetTop - l.offsetTop - 60)); };
          const draw = () => {
            const q = i.value.trim(), v = q && /[+\-*/%x×÷]/.test(q) ? calc(q) : null; let out = [];
            if (q.startsWith('?')) out.push([`Ask Kai: ${q.slice(1).trim() || 'anything'}`, 'AI', 'Kai would answer here']);
            else {
              if (v !== null) out.push([`= ${v.toLocaleString('en-US', { maximumFractionDigits: 8 })}`, 'CALC', `Copied ${v}`]);
              const s = steps(q); if (s.length) out.push([s.join(' + '), 'SENTENCE', `Done: ${s.join(', ')}`]);
              out.push(...find(q).map(t => [...t, `Opened ${t[0]}`]));
              if (q) out.push([`Search the web for "${q}"`, 'WEB', 'Would open your browser']);
            }
            sel = 0; l.replaceChildren(...out.slice(0, 5).map((o, n) => { const r = row(o[0], o[1]); r.tabIndex = -1; r.onclick = () => { sel = n; mark(); u.say(`${o[2]} (demo)`); }; return r; })); mark();
          };
          i.oninput = draw; draw();
          i.onkeydown = e => { const r = $$(l, '.it'); if (e.key === 'ArrowDown' || e.key === 'ArrowUp') { e.preventDefault(); sel = (sel + (e.key === 'ArrowDown' ? 1 : r.length - 1)) % r.length; mark(); } else if (e.key === 'Enter') r[sel]?.click(); else if (e.key === 'Escape') { i.value = ''; draw(); } };
          u.all('[data-v]').forEach(b => b.onclick = () => { i.value = b.dataset.v; draw(); });
        },
        care(el) {
          const u = shell(el, 'PC CARE', 'HEALTH', `<div class="line" data-u="29"><div><b class="num am sc" data-u="30">74</b><span class="mu">/100</span></div><div class="grow col"><div class="line"><span data-u="31">Memory</span>${meter('m')}<b class="am mv" data-u="32"></b></div><div class="line"><span data-u="31">Junk</span>${meter('j')}<b class="am jv" data-u="33"></b></div></div></div><div class="list">${[['Temp files', 84], ['Browser caches', 73]].map(j => `<label class="it"><input type="checkbox" checked value="${j[1]}"><span>${j[0]}</span><em>${j[1]} MB</em></label>`).join('')}</div><div class="line"><button type="button" class="b go">One-click optimize</button><button type="button" class="b rs">Scan again</button></div>`, 'Untick what you want to keep, then optimize');
          const [m, j] = u.all('.meter'), cs = u.all('input'), go = u.q('.go'), rs = u.q('.rs'); let busy = false;
          const picked = () => cs.reduce((a, c) => a + (c.checked ? +c.value : 0), 0);
          const set = (mem, junk, sc) => { fill(m, mem); u.q('.mv').textContent = Math.round(mem) + '%'; fill(j, junk / 2.2); u.q('.jv').textContent = Math.round(junk) + ' MB'; u.q('.sc').textContent = Math.round(sc); }; set(89, 157, 74);
          go.onclick = () => { if (busy) return; busy = go.disabled = true; cs.forEach(c => c.disabled = true); go.textContent = 'Optimizing…'; const n = picked(), end = 84 + Math.round(n / 157 * 10); tween(0, 1, 1600, k => set(89 - 25 * k, 157 - n * k, 74 + (end - 74) * k), () => { busy = false; go.textContent = 'Optimized'; u.say(`Freed ${n} MB of junk and 4.0 GB of memory (demo)`); }); };
          rs.onclick = () => { if (busy) return; cs.forEach(c => { c.disabled = false; c.checked = true; }); go.disabled = false; go.textContent = 'One-click optimize'; set(89, 157, 74); u.say('Scanned. 157 MB of junk found.'); };
        },
        ai(el) {
          const B = [['On this PC', 'Free and private. Nothing leaves this PC.'], ['Claude', 'Your own key. Questions go to Anthropic.'], ['OpenRouter', 'Your account. Questions go to OpenRouter.']];
          const qa = [['How does Wi-Fi work?', 'Your router turns data into radio waves. Your laptop hears them and turns them back.', 'How does Wi-Fi work?'], ['Set the volume to 40', 'Done, volume is at 40%. If something can\'t be undone, I ask you first.', 'Volume to 40']];
          const u = shell(el, 'NOVA & KAI', 'BRAIN', `<div class="chips">${B.map((b, i) => `<button type="button" class="b${i ? '' : ' on'}" data-b="${i}">${b[0]}</button>`).join('')}</div><div class="line grow" data-u="17"><div data-u="34">${kaiSVG}</div><div class="log" data-u="35"><div class="bub ai">Pick a brain, then ask me something.</div></div></div>${asks(qa)}`, B[0][1]);
          chat(u.s, qa); watch(u.s); u.all('[data-b]').forEach(b => b.onclick = () => { pick(u.all('[data-b]'), b); u.say(B[b.dataset.b][1]); });
        }
      };
    })();
    document.querySelectorAll('[data-screen]').forEach(el => SCREENS[el.dataset.screen](el));

    // ═══════════════════════════════════════════════════════════════
    // Control Deck — 3D Infinite Coverflow Carousel
    // ═══════════════════════════════════════════════════════════════
    const modules = [
      // BEACON (01-08)
      { id: 1, name: 'Plain English', desc: 'Understand whole sentences and natural language commands', category: 'BEACON', 
        summary: 'Type commands in plain English. Beacon parses your intent and routes to the right module automatically.',
        caps: ['Natural language parsing', 'Smart command routing', 'Fuzzy name matching', 'Multi-word commands'] },
      { id: 2, name: 'Apps & Files', desc: 'Open anything on your PC with a few keystrokes', category: 'BEACON',
        summary: 'Launch apps, open files, and browse folders without touching your mouse.',
        caps: ['App launching', 'File search', 'Recent files list', 'Path auto-complete'] },
      { id: 3, name: 'System Commands', desc: 'Control Windows settings instantly', category: 'BEACON',
        summary: 'Adjust settings, toggle features, and control Windows without digging through menus.',
        caps: ['Volume control', 'Brightness adjust', 'WiFi/Bluetooth toggle', 'Display settings'] },
      { id: 4, name: 'Calculator', desc: 'Quick math and unit conversions', category: 'BEACON',
        summary: 'Instant calculations with smart parsing. Convert units, percentages, and more.',
        caps: ['Math expressions', 'Unit conversions', 'Percentage calcs', 'Copy results'] },
      { id: 5, name: 'Focus Timer', desc: 'Pomodoro sessions to stay productive', category: 'BEACON',
        summary: 'Stay focused with customizable work/break intervals and gentle notifications.',
        caps: ['Pomodoro technique', 'Custom intervals', 'Session tracking', 'Desktop notifications'] },
      { id: 6, name: 'Reminders', desc: 'Never forget anything again', category: 'BEACON',
        summary: 'Set quick reminders with natural language. "Remind me in 30 minutes" just works.',
        caps: ['Natural time parsing', 'Recurring reminders', 'Snooze support', 'Desktop alerts'] },
      { id: 7, name: 'Voice Input', desc: 'Speak instead of typing', category: 'BEACON',
        summary: 'Press and hold to dictate. Works anywhere you can type.',
        caps: ['Push-to-talk', 'Real-time transcription', 'Punctuation commands', 'Multi-language'] },
      { id: 8, name: 'PC Health', desc: 'System diagnostics at a glance', category: 'BEACON',
        summary: 'Monitor CPU, RAM, disk, and network in real-time with smart alerts.',
        caps: ['Real-time monitoring', 'Usage history', 'Performance alerts', 'System info'] },
      // APPS (09-11)
      { id: 9, name: 'RAM Boost', desc: 'Free up memory instantly', category: 'APPS',
        summary: 'Clear cached memory and reduce RAM pressure with one click.',
        caps: ['Memory cleanup', 'Process optimization', 'Before/after stats', 'Auto-cleanup'] },
      { id: 10, name: 'Junk Cleaner', desc: 'Remove temp files and clutter', category: 'APPS',
        summary: 'Find and remove temporary files, cache, and system junk safely.',
        caps: ['Temp file cleanup', 'Browser cache', 'Windows cleanup', 'Size preview'] },
      { id: 11, name: 'Filee', desc: 'Convert 270+ file formats', category: 'APPS',
        summary: 'Drag and drop to convert images, documents, audio, video, and more.',
        caps: ['270+ formats', 'Batch convert', 'Quality options', 'No upload'] },
      // AI (12-18)
      { id: 12, name: 'Nova AI', desc: 'Local AI assistant, no internet', category: 'AI',
        summary: 'Chat with an AI that runs entirely on your PC. Private, fast, and free.',
        caps: ['Offline operation', 'No data leaves PC', 'Context memory', 'Code help'] },
      { id: 13, name: 'Kai (Claude)', desc: 'Cloud AI with your API key', category: 'AI',
        summary: 'Access Claude AI for deeper reasoning and longer conversations.',
        caps: ['Claude API', 'Your own key', 'Extended context', 'File analysis'] },
      { id: 14, name: 'Prompt Ring', desc: 'Rewrite selected text anywhere', category: 'AI',
        summary: 'Select text anywhere, hit a shortcut, and pick a rewrite style.',
        caps: ['Text selection', 'Multiple styles', 'Tone adjust', 'Works everywhere'] },
      { id: 15, name: 'Dotline Widgets', desc: 'Desktop life tracker', category: 'AI',
        summary: 'Beautiful widgets on your desktop for habits, goals, and daily tracking.',
        caps: ['Habit tracking', 'Goal progress', 'Daily stats', 'Custom widgets'] },
      { id: 16, name: 'Time Zones', desc: 'World clock on your wallpaper', category: 'AI',
        summary: 'See times around the world at a glance, right on your desktop.',
        caps: ['Multiple zones', 'Wallpaper overlay', 'Meeting planner', 'DST aware'] },
      { id: 17, name: 'Theme Engine', desc: 'Six visual styles', category: 'AI',
        summary: 'Customize the look with tactical, HUD, cyberpunk, CRT, and more themes.',
        caps: ['6 themes', 'Accent colors', 'Dark/light', 'Custom presets'] },
      { id: 18, name: 'Settings', desc: 'Configure everything', category: 'AI',
        summary: 'Fine-tune every aspect of NovaShieldHUD to work exactly how you want.',
        caps: ['All options', 'Hotkey config', 'Backup/restore', 'Updates'] }
    ];

    const categoryRanges = { BEACON: [0, 7], APPS: [8, 10], AI: [11, 17] };
    let currentModule = 0;
    let autoOrbitInterval = null;
    let isPaused = false;
    let isDragging = false;
    let dragStartX = 0;
    let dragOffset = 0;
    let wasDragged = false;
    let visitorTookOver = false;
    const cards = [];

    // DOM refs
    const viewport = document.getElementById('deck-viewport');
    const deckCurrent = document.getElementById('deck-current');
    const deckCategory = document.getElementById('deck-category');
    const deckPosition = document.getElementById('deck-position');
    const deckChips = document.querySelectorAll('.deck-chip');
    const modalBackdrop = document.getElementById('deck-modal-backdrop');
    const modal = document.getElementById('deck-modal');
    const modalClose = document.getElementById('deck-modal-close');

    // Check prefers-reduced-motion
    const prefersReducedMotion = window.matchMedia('(prefers-reduced-motion: reduce)').matches;

    function createCardBorderSVG() {
      // SVG path for 14px chamfered corners (top-left and bottom-right)
      return `<svg preserveAspectRatio="none" viewBox="0 0 320 410">
        <path d="M 14 0 L 320 0 L 320 396 L 306 410 L 0 410 L 0 14 Z"/>
      </svg>`;
    }

    function renderDeck() {
      if (!viewport) return;
      // Cards are built once and then moved, so they slide and keep their state.
      if (!cards.length) modules.forEach((mod, idx) => {
        const card = document.createElement('div');
        card.className = 'deck-card';
        card.setAttribute('role', 'group');
        card.setAttribute('aria-label', `Module ${mod.id}: ${mod.name}`);
        card.innerHTML = `
          <div class="deck-card-border" aria-hidden="true">${createCardBorderSVG()}</div>
          <div class="deck-card-bar" aria-hidden="true"></div>
          <div class="deck-card-bracket" aria-hidden="true"></div>
          <div class="deck-card-inner">
            <div class="deck-card-label"><span class="num">${String(mod.id).padStart(2, '0')}</span> // ${mod.category}</div>
            <h3 class="deck-card-title">${mod.name}</h3>
            <p class="deck-card-desc">${mod.desc}</p>
            <div class="deck-card-preview"></div>
            <div class="deck-card-status">[ OPEN FULL VIEW ]</div>
          </div>
        `;
        card.addEventListener('click', (e) => {
          if (wasDragged) return;
          if (idx !== currentModule) goTo(idx);
          else if (!e.target.closest('.deck-card-preview')) openModal(idx); // the preview is for playing with
        });
        viewport.appendChild(card);
        cards.push(card);
      });

      cards.forEach((card, idx) => {
        let offset = (idx - currentModule + modules.length) % modules.length;
        if (offset > modules.length / 2) offset -= modules.length;
        const near = Math.abs(offset) <= 3, preview = card.querySelector('.deck-card-preview');
        card.dataset.pos = near ? offset : 'off';
        card.classList.toggle('active', offset === 0);
        card.tabIndex = offset === 0 ? 0 : -1;
        preview.inert = offset !== 0;
        if (near && !preview.firstChild) SCREENS[modules[idx].id](preview);
      });

      // Update counter
      if (deckCurrent) deckCurrent.textContent = String(currentModule + 1).padStart(2, '0');
      if (deckCategory) deckCategory.textContent = modules[currentModule].category;
      
      // Update position bar (18 ticks)
      if (deckPosition) {
        deckPosition.innerHTML = '';
        for (let i = 0; i < modules.length; i++) {
          const tick = document.createElement('span');
          tick.className = 'deck-tick' + (i === currentModule ? ' active' : '');
          tick.addEventListener('click', () => goTo(i));
          deckPosition.appendChild(tick);
        }
      }

      // Update category chips
      updateChips();
    }

    function updateChips() {
      const currentCat = modules[currentModule].category;
      deckChips.forEach(chip => {
        const chipCat = chip.dataset.category;
        chip.classList.toggle('active', chipCat === currentCat);
        chip.setAttribute('aria-selected', chipCat === currentCat);
      });
    }

    function goTo(idx) {
      currentModule = idx;
      renderDeck();
      resetAutoOrbit();
    }

    function next() {
      currentModule = (currentModule + 1) % modules.length;
      renderDeck();
    }

    function prev() {
      currentModule = (currentModule - 1 + modules.length) % modules.length;
      renderDeck();
    }

    // Auto-orbit: advance every 2.8s
    function startAutoOrbit() {
      if (prefersReducedMotion || visitorTookOver) return;
      stopAutoOrbit();
      autoOrbitInterval = setInterval(() => {
        if (!isPaused && !isDragging && !modalBackdrop?.classList.contains('open')) {
          next();
        }
      }, 2800);
    }

    function stopAutoOrbit() {
      if (autoOrbitInterval) {
        clearInterval(autoOrbitInterval);
        autoOrbitInterval = null;
      }
    }

    function resetAutoOrbit() {
      stopAutoOrbit();
      startAutoOrbit();
    }

    // Pause on hover/focus
    const deckSection = document.getElementById('deck');
    // Once someone touches the deck it stops moving on its own.
    ['pointerdown', 'keydown'].forEach(t => deckSection?.addEventListener(t, () => { visitorTookOver = true; stopAutoOrbit(); }));
    deckSection?.addEventListener('mouseenter', () => { isPaused = true; });
    deckSection?.addEventListener('mouseleave', () => { isPaused = false; });
    deckSection?.addEventListener('focusin', () => { isPaused = true; });
    deckSection?.addEventListener('focusout', () => { isPaused = false; });

    // Category chip navigation
    deckChips.forEach(chip => {
      chip.addEventListener('click', () => {
        const cat = chip.dataset.category;
        const range = categoryRanges[cat];
        if (range) goTo(range[0]);
      });
    });

    // Button controls
    document.getElementById('deck-prev')?.addEventListener('click', () => { prev(); resetAutoOrbit(); });
    document.getElementById('deck-next')?.addEventListener('click', () => { next(); resetAutoOrbit(); });

    // Keyboard navigation
    document.addEventListener('keydown', (e) => {
      // Keys typed inside a live screen, or any text field, belong to it.
      if (e.target.closest?.('.scr, input, textarea') && e.key !== 'Escape') return;
      if (modalBackdrop?.classList.contains('open')) {
        // Modal open: ESC closes, arrows step
        if (e.key === 'Escape') closeModal();
        else if (e.key === 'ArrowLeft') { prev(); renderModalContent(); }
        else if (e.key === 'ArrowRight') { next(); renderModalContent(); }
        return;
      }

      const deckEl = document.getElementById('deck');
      if (!deckEl) return;
      const rect = deckEl.getBoundingClientRect();
      const inView = rect.top < window.innerHeight && rect.bottom > 0;
      
      if (inView) {
        if (e.key === 'ArrowLeft') { e.preventDefault(); prev(); resetAutoOrbit(); }
        else if (e.key === 'ArrowRight') { e.preventDefault(); next(); resetAutoOrbit(); }
        else if (e.key === 'Enter' && e.target.classList?.contains('deck-card')) { e.preventDefault(); openModal(currentModule); }
      }
    });

    // Drag/swipe support
    viewport?.addEventListener('mousedown', (e) => {
      wasDragged = false;
      if (e.target.closest('.scr')) return;
      isDragging = true;
      dragStartX = e.clientX;
    });

    document.addEventListener('mousemove', (e) => {
      if (!isDragging) return;
      dragOffset = e.clientX - dragStartX;
    });

    document.addEventListener('mouseup', () => {
      if (!isDragging) return;
      if (Math.abs(dragOffset) > 50) {
        wasDragged = true;
        if (dragOffset < 0) next(); else prev();
        resetAutoOrbit();
      }
      isDragging = false;
      dragOffset = 0;
    });

    // Touch swipe
    let touchStartX = 0;
    viewport?.addEventListener('touchstart', (e) => {
      touchStartX = e.target.closest('.scr input, .scr .go') ? null : e.touches[0].clientX;
    }, { passive: true });

    viewport?.addEventListener('touchend', (e) => {
      if (touchStartX === null) return;
      const touchEndX = e.changedTouches[0].clientX;
      const diff = touchEndX - touchStartX;
      if (Math.abs(diff) > 50) {
        if (diff < 0) next(); else prev();
        resetAutoOrbit();
      }
    }, { passive: true });

    // Horizontal wheel/trackpad (without hijacking vertical scroll)
    viewport?.addEventListener('wheel', (e) => {
      if (Math.abs(e.deltaX) > Math.abs(e.deltaY)) {
        e.preventDefault();
        if (e.deltaX > 20) next();
        else if (e.deltaX < -20) prev();
        resetAutoOrbit();
      }
    }, { passive: false });

    // ───── Modal ─────
    function openModal(idx) {
      if (!modalBackdrop || !modal) return;
      currentModule = idx;
      renderDeck();
      renderModalContent();
      modalBackdrop.classList.add('open');
      modalBackdrop.setAttribute('aria-hidden', 'false');
      modal.querySelector('button')?.focus();
    }

    function closeModal() {
      if (!modalBackdrop) return;
      modalBackdrop.classList.remove('open');
      modalBackdrop.setAttribute('aria-hidden', 'true');
      document.getElementById('modal-visual').replaceChildren();
      // Return focus to active card
      viewport?.querySelector('.deck-card.active')?.focus();
    }

    function renderModalContent() {
      const mod = modules[currentModule];
      document.getElementById('modal-label').textContent = `// WHAT YOU CAN DO INSIDE`;
      document.getElementById('modal-title').textContent = mod.name;
      document.getElementById('modal-summary').textContent = mod.summary;
      SCREENS[mod.id](document.getElementById('modal-visual'));
      
      const capsList = document.getElementById('modal-caps');
      capsList.innerHTML = mod.caps.map(c => `<li>${c}</li>`).join('');
    }

    modalClose?.addEventListener('click', closeModal);
    modalBackdrop?.addEventListener('click', (e) => {
      if (e.target === modalBackdrop) closeModal();
    });

    // Initialize
    renderDeck();
    startAutoOrbit();

    // ═══════════════════════════════════════════════════════════════
    // Theme Switcher
    // ═══════════════════════════════════════════════════════════════
    const themesGrid = document.getElementById('themes-grid');
    themesGrid?.addEventListener('click', (e) => {
      const card = e.target.closest('.theme-card');
      if (!card) return;
      
      const theme = card.dataset.theme;
      document.documentElement.dataset.theme = theme;
      
      themesGrid.querySelectorAll('.theme-card').forEach(c => c.classList.remove('active'));
      card.classList.add('active');
    });

    // ═══════════════════════════════════════════════════════════════
    // Support Tabs
    // ═══════════════════════════════════════════════════════════════
    const supportTabs = document.querySelectorAll('.support-tab');
    supportTabs.forEach(tab => {
      tab.addEventListener('click', () => {
        const tabId = tab.dataset.tab;
        
        supportTabs.forEach(t => {
          t.classList.remove('active');
          t.setAttribute('aria-selected', 'false');
        });
        tab.classList.add('active');
        tab.setAttribute('aria-selected', 'true');
        
        document.querySelectorAll('.support-panel').forEach(p => p.style.display = 'none');
        const panel = document.getElementById('support-' + tabId);
        if (panel) panel.style.display = 'block';
      });
    });

    // ═══════════════════════════════════════════════════════════════
    // FAQ Accordion
    // ═══════════════════════════════════════════════════════════════
    document.querySelectorAll('.faq-question').forEach(btn => {
      btn.addEventListener('click', () => {
        const item = btn.closest('.faq-item');
        const isOpen = item.classList.contains('open');
        
        document.querySelectorAll('.faq-item').forEach(i => {
          i.classList.remove('open');
          i.querySelector('.faq-question')?.setAttribute('aria-expanded', 'false');
        });
        
        if (!isOpen) {
          item.classList.add('open');
          btn.setAttribute('aria-expanded', 'true');
        }
      });
    });

    // ═══════════════════════════════════════════════════════════════
    // Smooth scroll for nav links
    // ═══════════════════════════════════════════════════════════════
    document.querySelectorAll('a[href^="#"]').forEach(link => {
      link.addEventListener('click', (e) => {
        const href = link.getAttribute('href');
        if (href === '#') return;
        
        const target = document.querySelector(href);
        if (target) {
          e.preventDefault();
          target.scrollIntoView({ behavior: 'smooth', block: 'start' });
          nav?.classList.remove('open');
        }
      });
    });
