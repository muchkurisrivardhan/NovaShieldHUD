# Releasing NovaShield HUD

One runbook, followed for every release. Vardhan signs and publishes. Agents (Builder, Guardian) never hold private keys and never publish.

**Hard rules**
- Releases are **roll-forward only**. Fix a bad release by shipping a higher version. A version number is **never reused**, even if its release was unpublished or deleted.
- The update channel has no betas (the version counter strips them).
- Never create a repo named `vantage`.
- Private keys never go on the VPS, CI, chat, or cloud sync. Agents only ever see public keys.
- Never push a tag until the public keys are embedded in the build and Guardian has signed off. The updater fails closed with empty `UpdateKeys`.
- A tag from `main` publishes LIVE unless the workflow creates a **draft** (`gh release create --draft`). Use the draft flow below.

Signing tool: `nsh_sign.py` (ed25519, channels `updates` and `catalog`, each with its own keys). Needs Python 3 and `cryptography`. Signed message: `NSH1\n<channel>\n<version>\n<expires>\n<filename>\n<sha256>`.

---

## 0. One-time setup: keys

Do this once on Vardhan's own PC, not on the VPS.

### 0.1 Get the tool and check it before running
1. Get `nsh_sign.py` byte-exact (scp from the VPS, `/root/outbox/nsh_sign.py`). The first SSH connection must show host key `SHA256:iod+mMK214R3dirpGdhMIx8rHiVsWvdrX+l99JkylTU`. Do not paste the script through chat.
2. Check the hash **before every run**, not just the first:
   - Windows: `certutil -hashfile nsh_sign.py SHA256`
   - Linux/macOS: `sha256sum nsh_sign.py`
3. It must equal the hash posted in the current Builder handoff. At the time of writing:
   `3644770ca56f80a9946202d4b3c720e3fb30d44197f96fac231a4e227a8e8c03`
   If it differs, **stop**. Do not run it. If the script was edited on purpose, the tests must be re-run and a new hash posted by Builder, then this runbook updated.

### 0.2 Generate two keys per channel, on separate media
Keep a **primary** and a **backup** key for each channel you use, so a lost or burned primary can be rotated. Each key lives on its own separate media (e.g. two different encrypted USB sticks), stored in different places.

```
python nsh_sign.py keygen --channel updates --out <MEDIA_A>/nsh-updates-primary.key
python nsh_sign.py keygen --channel updates --out <MEDIA_B>/nsh-updates-backup.key
```
Repeat with `--channel catalog` for MCP catalog signing if used (separate keys from updates).

- `keygen` prompts for a passphrase (never put it on the command line). Use a different strong passphrase per key.
- Store each passphrase in the password manager. Never in a file next to the key.
- **No extra copies** of the private keys: no cloud sync, no email, no photos, no "temporary" copy on the PC disk. The only copies are the one on each media.
- Keep the public key files (`.pub`) you get out of keygen. Public keys may be shared with Builder/Guardian/CI.

### 0.3 Test the keys (sign + verify)
Use a throwaway file, never a real installer.
```
echo test > t.bin
python nsh_sign.py sign --channel updates --key <MEDIA_A>/nsh-updates-primary.key --file t.bin --out t.manifest --version 0.0.1 --expires <future date>
python nsh_sign.py verify --channel updates --pub <primary.pub> --file t.bin --manifest t.manifest
```
Repeat for the backup key. Then confirm the negative cases fail: modify `t.bin` by one byte and verify again (must fail), and verify against the wrong channel (must fail). Delete `t.*` afterwards. Check `--expires` / `--min-version` flag semantics with `python nsh_sign.py <cmd> -h`.

### 0.4 Record the fingerprints
```
python nsh_sign.py fingerprint --pub <primary.pub>
python nsh_sign.py fingerprint --pub <backup.pub>
```
(`--pub` may be a file holding both keys.) Write the fingerprints in the password manager notes and send them to Guardian as the reference list. These are the ground truth for step 2.

### 0.5 Hand off public keys
Send only the `.pub` files to Builder. Builder embeds them in the build (`UpdateKeys`) on a branch for Guardian review. Primary + backup are both embedded.

---

## 1. Per-release checklist

### 1.1 Prepare (Builder)
- [ ] Choose the new version. It must be **strictly higher** than every version ever used, including unpublished ones. Counter = major*1e6 + minor*1e3 + build, and must match `Updater.Counter()` in the C# code.
- [ ] Release notes / CHANGELOG updated. Self-tests green.
- [ ] Open a PR; Guardian reviews anything touching the updater, keys, signing or workflow.

### 1.2 Fingerprint check of embedded keys (every build)
- [ ] From the source being released, extract the embedded `UpdateKeys` public keys and run `nsh_sign.py fingerprint` on them.
- [ ] They must exactly equal the reference fingerprints from step 0.4 (primary + backup). Any mismatch, extra key, or missing key = **stop, do not tag**.
- [ ] Guardian repeats this independently on the built artifact/source, not on Builder's word.

### 1.3 Draft build (CI)
- [ ] The workflow must create the release as a **draft** and print `SHA256SUMS.txt` to the CI log. Confirm `--draft` is in the workflow before tagging; if not, fix the workflow first via PR.
- [ ] Vardhan pushes the tag `vX.Y.Z` (only after the checks above and a per-release "yes, ship it" to Builder). CI builds x64 + arm64 installers and creates the draft.

### 1.4 Guardian hash comparison
- [ ] Guardian downloads the draft assets and computes SHA-256 of each.
- [ ] Compare against the hashes printed in the CI run log. All must match exactly (both installers + `SHA256SUMS.txt`). Any difference = delete the draft, investigate, and ship under a **new** version, not a retag.
- [ ] Guardian posts the hashes and a pass/fail verdict.

### 1.5 Sign (Vardhan only, on his PC)
- [ ] Verify `nsh_sign.py` SHA-256 again (step 0.1).
- [ ] Download the installers from the draft and re-check their SHA-256 against Guardian's verified list.
- [ ] Plug in the primary key media, then for each installer:
```
python nsh_sign.py sign --channel updates --key <MEDIA_A>/nsh-updates-primary.key --file <installer> --out <installer>.manifest --version X.Y.Z --expires <date> [--tag vX.Y.Z]
python nsh_sign.py verify --channel updates --pub <primary.pub> --file <installer> --manifest <installer>.manifest
```
- [ ] Upload the manifests to the **draft**. Unplug the media.

### 1.6 Test on a clean Windows VM (before publishing)
- [ ] Fresh Windows VM snapshot with no prior NSH. Install the new version from the draft assets; launches, version correct.
- [ ] **Update test:** on another fresh VM (or reverted snapshot), install the **previous** released version, then run the in-app "Check for updates" against the new (signed) release. It must offer the update, verify the signature, and install.
- [ ] Negative test: tamper with one byte of the installer or manifest; the updater must refuse.
- [ ] Note the C# verifier (BouncyCastle) can't be built on the VPS, so this VM run is the first real test of it. Record the result in the PR/issue.

### 1.7 Publish (Vardhan only)
- [ ] Only after 1.4, 1.5, 1.6 all pass: click Publish on the draft (or `gh release edit vX.Y.Z --draft=false`).
- [ ] Re-test auto-update from the previous version against the **live** release once more.

---

## 2. Bad release: roll forward only

Never re-tag, overwrite assets, or reuse a version. Never "fix in place".
1. **Unpublish**: set the release back to draft (`gh release edit vX.Y.Z --draft=true`) or delete the release so the updater no longer offers it. Leave the tag/version number permanently burned.
2. **Ship the fix**: new, higher version (`vX.Y.Z+1`), run this whole checklist from 1.1. If a key is suspected compromised, rotate to the backup key (and embed a replacement) in that release.
3. **Post a notice**: GitHub release notes / README / site with what was wrong, who is affected, and to update to the fixed version.

**Bad-release card (quick version):** no downgrade (the updater refuses lower versions, and re-publishing an old one does nothing for copies that already updated). Fix = next higher version through the draft flow. Dev builds, Guardian reviews (PASS names the commit hash), Vardhan publishes. Users are told in the release notes of the fix, plus a pinned notice on the latest release. A dangerous (not just buggy) build: also tell users to reinstall manually from a verified source. A version that was ever published or signed is spent, even if the release was deleted.

## 3. Bridge-release note (read before any release that changes the update check)

Copies of NovaShield HUD up to **v0.9.2** use the old **unsigned** update check. They will take the first signed-update release (A0) through that old path: they trust the download without signature verification. Those users therefore get the signed-capable build only via the old unverified path, once. After A0, installed copies verify signatures.

Consequences:
- A0 is the bridge release: treat it as the highest-risk one (Guardian reviews it fully).
- The old path cannot be fixed retroactively. Do not rely on signing to protect users still on <= v0.9.2.
- Mention this in the A0 release notes.

## 4. Never
- No repo named `vantage`.
- No private keys, passphrases, or `--key` files in the repo, CI secrets, chat, or VPS.
- No tag before the keys are embedded and fingerprint-checked.
- No publish without the explicit per-release go-ahead.
- No renaming the GitHub account and no deleting or renaming the repo: a freed name can be registered by anyone, and old unsigned clients follow the redirect.
- No signing a manifest for installers you did not download and hash-check yourself. `sign --dist` only proves installers == sums file; the comparison with the CI log of a run you triggered is the real control.
- No unencrypted private keys: `sign` refuses them. Keep one encrypted key per medium, passphrases in a password manager, no extra copies.

## 5. CI toolchain gates (before the first signed release)
- Actions pinned by full commit SHA (done on `a0-bridge`: checkout, setup-dotnet).
- Inno Setup pinned (`--version 6.7.1`), installed unconditionally; download the pinned `.nupkg`, compare its SHA-512 to a value committed in the repo, install from that local source; fail unless `ISCC.exe` reports 6.7.1.
- Exact SDK via `global.json` (Vardhan's call); BouncyCastle version confirmed on NuGet with a lock file; CI uses `dotnet restore --locked-mode`.
- Job log prints SDK, Inno and action SHAs so the per-release review reads the toolchain from the same log as the hashes.
- GitHub settings (Vardhan): 2FA, `v*` tag ruleset (only he creates release tags), `main` branch protection, narrowed or fine-grained token. Optional: `actions/attest-build-provenance` and `gh attestation verify`.

## 6. Key compromise response
Both keys are trusted by every installed client until a new build replaces them. If the primary leaks, the backup cannot revoke it remotely. Plan: stop publishing, post a public notice, ship a build with a new key set signed by the backup, tell users to update manually. Rotation alone does not fix a leak. Lose both keys = no future updates; users reinstall manually.

## 7. Exceptions log (shortcuts taken, kept on record)
| Date (UTC) | What | Why | Exposure |
|---|---|---|---|
| 2026-12-06 | v0.9.3 draft (Aaru look) built, then deleted unpublished. Tag `v0.9.3` kept. | Direction changed to the slate look. | None: never public. |
| 2026-12-06 | v0.9.4 tag spent; run cancelled, no release. | Tagged before the spec fixes landed. | None: no release. Version number burned. |
| 2026-12-06 | **v0.9.5 published through the old unsigned update check**, built by the unpinned workflow on `main`, pushed with the broad shared `gh` token (still has `delete_repo`), before Vardhan had installed the draft and checked Settings on Windows. | Vardhan's "go for 9.5" for a UI-only release; signing keys do not exist yet. | Hashes matched CI log and `SHA256SUMS.txt` (Guardian), two styles-only PASSes on `ab2bdd4`. No signature; first real render happens after release. Fix path = v0.9.6 via the draft flow. **Status: published 2026-12-06, release later deleted** (tag kept). |
| 2026-12-07 | **v0.9.6 tagged by an agent** (Claude Code, at Vardhan's in-chat request) **straight from `main`, without a PR or Guardian review**: commit `0db51e4` pushed to `main`, then tag `v0.9.6`. CI built it as a draft. | The agent hadn't read this runbook yet. | None public: draft only, never published or signed. But `main` still had the five unbuilt Settings restyle commits (`fd936a5`..`ab2bdd4`): **built from `0db51e4` and run on Windows, its Settings window throws on open** (same as 0.9.5). **Do not publish the v0.9.6 draft**; version 0.9.6 is spent. Fix = v0.9.7 via this runbook. |
| 2026-12-07 | Root cause of the 0.9.5 (and 0.9.6) Settings failure, reproduced on Windows: `XamlParseException: Cannot find resource named 'WindowBg'` in `SettingsWindow.InitializeComponent`. The "(unbuilt)" Aaru/slate restyle of `SettingsWindow.xaml` refers to a `WindowBg` resource the window can't resolve, and went out without the window ever being opened. | | v0.9.7 replaces that XAML; its Settings was opened and rendered on Windows (deck, pages; Tactical, Classic, HUD) before the PR. Lesson for the checklist: open every changed window on Windows before tagging. |
| 2026-12-07 | **v0.9.6 and v0.9.7 published outside the board flow; the release was created by `github-actions[bot]` from tag `v0.9.7`.** Vardhan's reply when asked: "9.7 done". Who published is not explicitly confirmed. This supersedes the v0.9.6 row above, which recorded it as a never-published draft. | Vardhan's call. | **No Guardian review before release.** Review afterwards: t_2c4163bd at `9598779`, 0 blocking. |
| 2026-12-07 | **Releases v0.9.3 to v0.9.6 deleted, tags kept.** | Unknown. | Who deleted them is not confirmed. Versions stay spent. |
| 2026-12-07 | **No v0.9.8, per Vardhan:** "don't build any new tag; 9.7 works with all features, go ahead with that". v0.9.7 is the shipping build with the **known open risks** below, all accepted ("no v0.9.8 per Vardhan, 2026-12-07"). Next free version: v0.9.8. | Vardhan's decision. | See the risk list below. |

**Known open risks in v0.9.7 (accepted, not fixed):**
1. `powershell.exe` and `Dism.exe` launched by bare name from the elevated helper (`PcCareAdmin.cs:253`, `:262`). Review: by the next release that touches PcCareAdmin.cs, or 2027-03-07, whichever comes first.
2. Delete race (TOCTOU) in `C:\Windows\Temp`. Review: by the next release that touches PcCareAdmin.cs, or 2027-03-07, whichever comes first.
3. The elevated binary sits in a user-writable per-user install folder. Review: by the next release that touches PcCareAdmin.cs, or 2027-03-07, whichever comes first.
4. Destructive actions have no confirmation. Review: by the next release that touches PcCareAdmin.cs, or 2027-03-07, whichever comes first.
5. No audit log for admin jobs. Review: by the next release that touches PcCareAdmin.cs, or 2027-03-07, whichever comes first.
6. Crash log has no size cap. Review: by the next release that touches PcCareAdmin.cs, or 2027-03-07, whichever comes first.

**Open items:**
- Not yet reviewed: the Brain page, `CardDeck.cs` and the other Settings files. N4 is in the risk list.
- Smaller notes: update services may be left stopped if the cache script times out; the Recycle Bin is emptied with no confirmation.
- Install location (per-user vs an opt-in Program Files install) is an OPEN decision, to be settled with the signed-update design.
