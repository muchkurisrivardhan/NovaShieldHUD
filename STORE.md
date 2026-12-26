# Publishing NovaShield HUD to the Microsoft Store (free signing)

This packages NovaShield HUD as an **MSIX** and submits it through the Store. Microsoft
re-signs the package with its own certificate after it passes certification, so there
are **no SmartScreen warnings and no certificate to buy**. (An EXE/MSI uploaded to the
Store is *not* re-signed — that is why we ship MSIX. Your existing Inno Setup EXE
installer under `installer/` is unaffected and still works for direct downloads.)

**What's in the Store package:** the core apps **Beacon** (launcher) + **Dotline**
(widgets), matching the installer's *compact* set. The optional third-party **Filee**
converter is **not** included (it pulls large separate dependencies fetched at install
time; add it later as an in-app download if wanted). This is a packaging decision, not
an app change.

You do each numbered step once. Nothing here is automated on your behalf.

## 1. Create the free developer account
- Go to **https://storedeveloper.microsoft.com** and start there.
  (Other entry points show the legacy *paid* registration — only this URL gives the
  free individual account.)
- Sign in with the Microsoft account that will own the app and finish registration.

## 2. Reserve the app name
- Partner Center → **Apps and games → New product → MSIX or PWA app**.
- Reserve **NovaShield HUD** (must be available).

## 3. Copy the 3 identity values into the manifest
In Partner Center, open the app → **Product management → Product identity**:

| Partner Center field        | Put it into `packaging/AppxManifest.xml`         |
|-----------------------------|--------------------------------------------------|
| Package/Identity **Name**   | `Identity Name="..."`                            |
| **Publisher** (`CN=...`)    | `Identity Publisher="CN=..."` (exact, incl. CN=) |
| **Publisher display name**  | `<PublisherDisplayName>...</PublisherDisplayName>` |

Replace the three `PLACEHOLDER-...` strings. **Do not invent these** — a mismatch
fails certification. Leave `Version` and `ProcessorArchitecture` alone — the workflow
sets them.

## 4. Build the .msix
- GitHub → **Actions → "msix" → Run workflow** (branch `main`), or push a `v*` tag.
- It publishes Beacon + Dotline self-contained for **x64** and **arm64**, packs each
  with `makeappx`, and uploads them as artifacts.
- Download `NovaShieldHUD-x64.msix` and `NovaShieldHUD-arm64.msix`.
  Unsigned on purpose — that is what the Store expects.

## 5. Submit in Partner Center — data collection matters here
- App → **Packages** → upload both `.msix` files.
- **Age ratings**: complete the questionnaire.
- **Privacy policy URL — REQUIRED for this app.** NovaShield HUD can send data off the
  device, so you must provide a privacy policy URL and declare it. Specifically:
  - **BYO Anthropic API key:** the user enters their *own* Anthropic key in Settings;
    when they use the cloud brain, their prompts/text go to **Anthropic's API** under
    their own key. Declare that the app transmits user-provided content to a
    third-party AI service (Anthropic) at the user's direction, using a key the user
    supplies. The app does not collect the key for you.
  - **Email assistant (IMAP/MailKit):** connects to the user's own mail server with
    credentials the user provides, to read their inbox locally.
  - **Local AI / voice (LLamaSharp, Whisper):** run **on-device**; no transmission.
  - Net declaration: *"App functionality" / "Other" data the user chooses to send to
    third-party services (Anthropic, the user's email provider) using the user's own
    credentials; nothing is collected by the publisher.* A short privacy page stating
    this and linking Anthropic's and (generic) email handling is enough.
- Submit. Certification is typically **a few business days**.

## 6. MSIX container implications (read — two real ones)
- **Settings/logs beside the exe:** writes are **virtualized** to the per-package
  `...\AppData\Local\Packages\<identity>\LocalCache\...` area. They still work; the
  files just aren't literally next to `Beacon.exe`. No code change needed.
- **Autostart at sign-in:** the installed app sets an `HKCU\...\Run` value itself. In
  the MSIX container that registry write is **virtualized and does nothing real**, so
  the package instead declares a **startupTask** extension (already in
  `packaging/AppxManifest.xml`, shipped `Enabled="false"`). After install the user
  enables it under **Windows Settings → Apps → Startup → NovaShield HUD**, or the app
  can request it via the StartupTask API. Behavior with a fresh install is unchanged
  (off by default).
- **Full trust:** `runFullTrust` + `Windows.FullTrustApplication` keep all Win32 APIs
  (system stats, hotkeys, shell, audio, etc.) working.
- **Self-updater:** Beacon's "Check for updates" (the Inno Setup/GitHub release flow)
  will not apply inside an MSIX — **Store-installed apps update through the Store**.
  Leave the in-app updater for the EXE build; Store users get updates from step 7.

## 7. Updating later
- Bump the 4-part version. The workflow derives it from the tag and drops any
  prerelease suffix: tag `v0.10.0` → MSIX `0.10.0.0`; `v0.10.0-beta.2` → `0.10.0.0`
  (so avoid colliding beta/final numbers for Store builds). Each update must be a
  **higher** version than the last.
- Run the workflow (or push the tag), download the new `.msix` files, upload as a new
  submission.

---
Reminder: this repo change is **packaging only** — no app behavior was modified.
