# Beacon Drive (beta demo in app)

> **Status: BETA DEMO IN APP.** A first, limited slice of Beacon Drive is inside NovaShield HUD
> from the `v0.10.0-beta.2` pre-release onwards: type a command and it operates the window you were
> in, one step at a time, with your own AI key. It is a **beta**: expect rough edges, and read
> [what the beta demo does and doesn't do](#whats-in-the-beta-demo) before trying it. The full
> design below (voice, local mode, overlay highlights, change detection) is still in development.
> Stable releases up to and including v0.9.7 do not contain Beacon Drive, and the
> `v0.10.0-beta.1` pre-release was an announcement only, with no app binary.

## Try the beta demo

1. Download **NovaShieldHUD-Setup-x64.exe** (or `-arm64` for ARM PCs) from the
   [v0.10.0-beta.2 pre-release](https://github.com/muchkurisrivardhan/NovaShieldHUD/releases/tag/v0.10.0-beta.2)
   and install it. Windows may show a SmartScreen warning for an unsigned beta build.
2. **Add your own AI key** (Beacon Drive has no built-in key): open Beacon's Settings > **Brain** >
   Accounts & keys and either paste your **Anthropic (Claude) API key** or **connect OpenRouter**.
   If OpenRouter is your chosen brain it is used; otherwise your Claude key is used (with the Claude
   model chosen on the Brain page). Subscription sign-ins and the on-PC model are not supported by
   this beta. With no key, Beacon Drive shows a setup message and does nothing.
3. Click into the app you want it to operate (Notepad is a good first test).
4. Open the launcher (Alt+Space by default), type **drive**, and pick **Beacon Drive (Beta)**.
   You can also bind it to a shortcut in Settings > Shortcuts.
5. A small **Beacon Drive BETA** panel opens in the bottom-right corner, showing which window it
   drives. Type a command such as `type "hello from Beacon Drive" in the document` and press Enter.
6. Watch the step log. If a step looks destructive, the panel asks **Allow once / Don't** first.
   **Stop** at any time with the Stop button or by pressing **Esc twice**.

## What's in the beta demo

| | Beta demo (v0.10.0-beta.2) |
|---|---|
| Input | **Text only.** No voice yet. |
| Perception | A Windows **UI Automation** snapshot of the one window that was in front when you opened Beacon Drive: each visible element's type, name, value and rectangle, numbered, as compact text (up to 250 elements). No screenshots are taken or sent. |
| Decision | Your own brain from Settings > Brain: **Claude by API key** or **OpenRouter**. One request per step. |
| Action | **One action per step**: click (UI Automation Invoke / Toggle / Select pattern first, a real mouse click at the element's centre if none), type (ValuePattern SetValue first, typed keystrokes if not), or a key chord (Enter, Tab, Ctrl+S...). At most **10 steps** per command; the window is re-read after every step. |
| Safety | Sentinel-style check before each action: anything that looks like delete, remove, send, submit, purchase/pay/buy, close, discard / close without saving (by the target's name, the key chord, or the AI's own "risky" flag) waits for **Allow once / Don't**. Every step goes into Sentinel's activity log as "Beacon Drive". **Esc Esc** (within 0.7 s) or **Stop** halts at once; while a command runs, the Esc key is reserved for stopping. |
| Visibility | A small always-on-top panel with a step-by-step log. |

**Not in the beta demo yet** (planned, see the design below): voice, a fully local mode, the
click-through overlay that highlights targets, change detection and verification, pausing when you
touch the mouse or keyboard, Sentinel countdowns and never-automate lists, multiple windows or apps in
one command, a planner model, skills, pixel/vision fallback, and storing keys in Windows Credential
Manager (the beta uses the existing Settings > Brain key storage, encrypted for your Windows account
with DPAPI on this PC).

**Known beta limits:** it can only drive what UI Automation exposes (games and custom-drawn apps
often show nothing); apps running as administrator can't be driven from a normal Beacon; a real click
is refused if another window (including the Beacon Drive panel) covers the target; the safety check
is word-based and deliberately over-cautious, so it will sometimes ask when nothing is at risk.
Each step makes one AI request with your key, which your AI provider bills as usual.
**This build was compiled and packaged by CI only; it has not yet been run on Windows by the
maintainers before this pre-release.** Please report what works and what doesn't.

## What Beacon Drive is

Beacon Drive is fast voice and text computer control inside NovaShield HUD. You speak or type
what you want ("open Notepad and type the shopping list", "reply to this email saying I'll be late")
and Beacon Drive operates your Windows apps for you, step by step, while you watch, with you able
to stop it at any moment.

The first slice of the Windows integration ships as the **beta demo** described above; the rest
of this page is the full design, most of which is still in development.

## How it will work (full design)

- **Sees the screen as structure, not pixels.** Beacon Drive reads the Windows **UI Automation**
  tree of the app you're using (names, roles, positions and values of buttons, fields and menus)
  in one cached request, and compresses it into a short numbered list. That's a few KB of text
  instead of megabytes of screenshots.
- **Change detection instead of re-screenshotting.** It listens for UI Automation events (focus,
  structure and value changes, new windows) and the screen regions that changed, so it knows
  *what* changed and *where* and can confirm an action worked without asking a model again.
  A cropped picture is only used as a fallback for apps with poor accessibility.
- **A small fast model for actions, a larger model for planning.** Simple commands ("click X",
  "type Y into Z", "scroll down", "open an app") are resolved by local rules and recorded skills
  with no model call at all. Anything else goes to a small, fast model that picks the next action
  from the element list. Long requests are planned by a larger model in parallel, while the first
  step is already running, and the plan is re-checked after every step.
- **Starts while you're still talking.** With voice, Beacon Drive can begin the first step of a
  multi-part command before you finish the sentence, **only for reversible steps** (focus, open,
  navigate, scroll, type into an empty field).
- **Sentinel pause-and-review before destructive actions.** Before every action, Sentinel checks
  it locally. Anything risky (Send, Delete, Pay, Buy, Submit, Publish, typing into a terminal, and
  so on) pauses with a countdown and **Approve / Deny**; high-risk actions are denied if you don't
  answer. Some actions (such as erasing a disk) are never automated. Every action is written to a
  local log you can review or delete.
- **You always win.** Press **Esc twice** (within a second), click the overlay's Stop button, press
  the Beacon hotkey or say "stop", and Beacon Drive cancels what's queued and any request in flight.
  If you touch the mouse or keyboard yourself, it pauses at once and stays paused until you say
  "continue".
- **Overlay annotations.** A click-through overlay highlights each target before it is clicked and
  shows step notes ("Step 2/3: typing message") and the Sentinel countdown. An explain mode circles
  the target without clicking, for learning. The overlay is excluded from Beacon Drive's own captures.

## Your AI, your PC

- **Bring your own API key,** or use a **fully local mode** that runs on your PC with no key and
  no account.
- **Keys stay on your PC,** stored in **Windows Credential Manager** (this user, this machine,
  no roaming). They are never written to config files, logs or crash reports, and they are
  **never sent to our servers**: requests go directly from your PC to the AI provider you chose.
- In local mode nothing leaves your PC. With a cloud key, Beacon Drive sends the element list as
  text and, only when needed, a cropped part of the screen, never your whole desktop by default.
  You will be able to mark apps and windows (a password manager, your bank) that are never captured
  or acted on without your confirmation.
- Signing in with a consumer AI subscription (instead of an API key) is not offered: AI providers
  don't currently allow third-party apps to do that. It will be added only if and when a provider
  allows it.

## Prototype measurements

A prototype of the perceive → decide → Sentinel → act → verify loop was built and measured.

| Measurement | Result |
|---|---|
| Per step, end to end, local rules path (no model) | **33–76 ms** |
| Decide (local rules) | 0.02–0.3 ms |
| Act | 0.2–1.8 ms |
| Verify (via tree change) | about 5 ms |
| Element list vs. screenshot of the same screen | 0.23–0.31 KB vs. 16–23 KB |
| First action of a 3-step command spoken over 8.0 s | done at **3.27 s**, before the sentence ended |
| Sentinel on "Delete all notes" | paused, denied, and the app's own log confirms it never ran |

### Honest limits

- **No AI model was in the measured loop yet.** The numbers above cover perception, action and
  verification on the local rules path only. The model-backed path is written but untested;
  its target (under 1 second per step) is an estimate until it is measured on Windows.
- **The prototype ran on Linux (X11)** with a test app that publishes its own element tree,
  standing in for Windows UI Automation. Real Windows UI Automation snapshot times still have
  to be measured.
- The local rules only handle simple commands, and speech was simulated, not recognised.
- It will be slower on apps that can only be understood from pixels (games, canvas apps, video
  editors), where a vision model has to look at the screen.
- There are no benchmark results yet, so no speed or success-rate claims are made beyond the
  table above.

## Roadmap

| Phase | What it delivers | Done when |
|---|---|---|
| **P0** (done) | Latency prototype of the full loop, with streaming and overlay | 33–76 ms per step on the local path; first action before the end of speech; Sentinel deny works |
| **P1: Beacon Drive (text)** (beta demo in app since v0.10.0-beta.2; not yet complete) | Inside NovaShield HUD on Windows: type a command in Beacon → UI Automation snapshot → local rules or your own API key → act → overlay highlight → Sentinel → Esc-Esc / Stop / pause on your input. Keys in Credential Manager | 20 scripted tasks across Notepad, Explorer, Settings, Edge and Mail at ≥ 90% success; zero risky actions without Sentinel |
| **P2: Voice** | Local streaming speech recognition, push-to-talk then a wake phrase, many languages, starting early on reversible steps with rollback | First action before the end of speech on at least half of multi-part commands |
| **P3: Pixels** | Changed-region capture, cropped vision for poorly accessible apps, redaction zones, multiple monitors | Tasks in pixel-only apps pass; nothing from a redacted zone ever leaves the PC (tested) |
| **P4: One-click** | Installer integration, first-run setup, a local model downloaded in the background, local mode out of the box | Clean Windows 10 and 11 PCs go from install to first command in under 2 minutes |
| **P5: Polish** | Skill recorder, parallel planner, optional real-time cloud voice, a public Windows task benchmark, a running cost counter and budget caps | Published, reproducible latency and success numbers |

Progress will be noted in [CHANGELOG.md](../CHANGELOG.md) and on the
[Releases](https://github.com/muchkurisrivardhan/NovaShieldHUD/releases) page.
