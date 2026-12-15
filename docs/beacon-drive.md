# Beacon Drive (beta preview)

> **Status: BETA PREVIEW, in development. Beacon Drive is not in the NovaShield HUD app yet.**
> No released version of NovaShield HUD (up to and including v0.9.7) contains it, and the
> `v0.10.0-beta.1` pre-release that announces it ships **no new app binary**. It is coming
> in a future version. This page describes the design and what has been measured so far.

## What Beacon Drive is

Beacon Drive is fast voice and text computer control inside NovaShield HUD. You speak or type
what you want ("open Notepad and type the shopping list", "reply to this email saying I'll be late")
and Beacon Drive operates your Windows apps for you, step by step, while you watch, with you able
to stop it at any moment.

It is the first release of the feature as a **beta preview**: the plan and a latency prototype exist;
the Windows integration is the next phase of work.

## How it will work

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
| **P1: Beacon Drive (text)** | Inside NovaShield HUD on Windows: type a command in Beacon → UI Automation snapshot → local rules or your own API key → act → overlay highlight → Sentinel → Esc-Esc / Stop / pause on your input. Keys in Credential Manager | 20 scripted tasks across Notepad, Explorer, Settings, Edge and Mail at ≥ 90% success; zero risky actions without Sentinel |
| **P2: Voice** | Local streaming speech recognition, push-to-talk then a wake phrase, many languages, starting early on reversible steps with rollback | First action before the end of speech on at least half of multi-part commands |
| **P3: Pixels** | Changed-region capture, cropped vision for poorly accessible apps, redaction zones, multiple monitors | Tasks in pixel-only apps pass; nothing from a redacted zone ever leaves the PC (tested) |
| **P4: One-click** | Installer integration, first-run setup, a local model downloaded in the background, local mode out of the box | Clean Windows 10 and 11 PCs go from install to first command in under 2 minutes |
| **P5: Polish** | Skill recorder, parallel planner, optional real-time cloud voice, a public Windows task benchmark, a running cost counter and budget caps | Published, reproducible latency and success numbers |

Progress will be noted in [CHANGELOG.md](../CHANGELOG.md) and on the
[Releases](https://github.com/muchkurisrivardhan/NovaShieldHUD/releases) page.
