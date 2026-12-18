## <p align="center">GenshinSlimmer & SlimmerLauncher</p>

<p align="center">
  <img width="380" alt="GenshinSlimmer & SlimmerLauncher Logo" src="gensh_slimmer_launcher_logo.png" />
</p>

<p align="center">
  <a href="https://github.com/dnullptr/GenshinSlimmer/releases"><img src="https://img.shields.io/badge/SlimmerLauncher-v1.0%20(GenshinSlimmer%20v15)-238636?style=for-the-badge&logo=github" alt="SlimmerLauncher v1.0" /></a>
  <a href="https://ko-fi.com/dnullptr"><img src="https://img.shields.io/badge/Support%20on-Ko--fi-29ABE0?style=for-the-badge&logo=kofi&logoColor=white" alt="Ko-fi" /></a>
  <a href="https://paypal.me/dnullptr"><img src="https://img.shields.io/badge/Donate-PayPal-00457C?style=for-the-badge&logo=paypal&logoColor=white" alt="PayPal" /></a>
</p>

<p align="center">
  <b>Smart delta game updater &amp; disk-space slimmer for Genshin Impact</b> — bypasses HoYoPlay's 45–50 GB update repairs, keeps pre-rendered cutscenes &amp; BeyondUGC audio stubbed at <code>0 KB</code>, and auto-syncs live server manifests.
</p>

---

### Download & Version

- **Recommended:** **SlimmerLauncher v1.0** *(Standalone C# WinUI 3 `.exe` powered by **GenshinSlimmer v15 Engine**)* — download `SlimmerLauncher-v1.0-win-x64.zip` from [GitHub Releases](https://github.com/dnullptr/GenshinSlimmer/releases), extract anywhere, and run `SlimmerLauncher.exe` (no PowerShell scripts or copying into the game folder required).
- **Legacy PowerShell editions:** `GenshinSlimmer_GUI.ps1` / `GenshinSlimmer.ps1` (**v14**).

---

### What's New in SlimmerLauncher v1.0 — GenshinSlimmer v15 Engine (2026 Dec)
- **Standalone WinUI 3 Game Launcher (`SlimmerLauncher.exe`):** Dark Mica app with automatic HoYoPlay/Registry game discovery from any folder, built-in **Launch Game**, and **The Slimmer v15** management suite.
- **Smart Sophon Delta Updater (Bypasses HoYoPlay's 50+ GB Repair):**
  - Uses HoYoverse's official Sophon diff API (`getGameBranches` + `getPatchBuild` + `getBuild`, including Pre-Download when open) and binary `HDIFF13` patching (`SharpHDiffPatch.Core` + `ZstdSharp`).
  - **Skips all `0 KB` stubbed `.usm` cutscenes and missing/stubbed `BeyondUGC` audio** — updating `7.2.0 -> 7.3.0` downloads only **~5.7–7.9 GiB** instead of triggering HoYoPlay's **50+ GiB** repair!
  - **Pre-Update Traveler Gender Filter:** Optionally skip opposite-gender cutscenes in new patches before downloading (auto-stubs them at `0 KB` cleanly).
  - Auto-updates `config.ini`, `ScriptVersion`, `res_revision`, `res_revision_eternal`, `res_versions_persist`, and `pkg_version`.
- **Genshin 7.3 Cutscene Coverage:** Splits **Snezhnaya 7.0–7.2** (`8`, safe preset) from **Snezhnaya 7.3** (`8b`, `AQ7033`–`AQ7037`), plus `Natlan EQ` (`EQ4025722`).

---

### Prior Version History

- **v14 (2026 Nov):** Added **Live Server Revision Auto-Fetch** (`query_cur_region` protobuf decryption before launch) and PR #20 (**@DarRahman**) silent-update recovery (`res_revision_eternal` sync + clearing `Persistent\VideoAssets\*.tmp` and `*versions_remote*`).
- **v13 (2026 Nov):** Added WPF Dark GUI (`GenshinSlimmer_GUI.ps1`), split 7.0–7.1 / 7.2 Snezhnaya options, experimental `pkg_version` sync (`[P]`), Prologue `Cs_102*` / `*Backstory*`, and auto-refreshing `.bak` manifests.
- **v12 (2026 Oct):** Fixed 7.1 strict `"hash"` validation (`ef46db3751d8e999`), suffix matching for `VideoAssets/` prefix changes, and multi-manifest `*versions*persist*` scanning.
- **v11 (2026 Sep):** Replaced Windows ACL Deny locks with `res_versions_persist` manifest sync (`[M]`), Revision Manager (`[R]`), UAC auto-elevation, and legacy ACL cleanup (`[U]`).

---

### Key Features
- **Delta Patch Engine:** Updates major/minor patches (`7.x -> 7.y`) via HTTP `Range` diffs + HDiffPatch without wiping stubs.
- **Anti-Redownload Manifest Engine:** Synchronizes `res_versions_persist` (and audio variants) + `res_revision` / `res_revision_eternal` so the in-game checker validates `0 KB` stubs as intact.
- **Supported Targets:** Mondstadt, Liyue, Inazuma, Sumeru, Fontaine, Natlan, Nod-Krai, Snezhnaya (split `7.0–7.2` / `7.3`), Events & Misc, **BeyondUGC** audio cache, and **Boy/Girl Traveler** duplicates.
- **NTFS LZX Compression:** One-click `compact.exe /EXE:LZX` support for extra disk savings.

---

### Major Updates Note
For game updates (`7.x -> 7.y`), update **inside `SlimmerLauncher.exe`** instead of HoYoPlay so HoYoPlay doesn't repair/re-download your stubbed `BeyondUGC` and `.usm` files. After launching a new version for the first time, if a silent hotfix triggers at the login door, close the game and click **Auto-Fetch R & Full Sync** in the **Revisions & Hotfixes** tab.

---

### Support the Project
I've been building and maintaining GenshinSlimmer for over a year to save the community 40–50+ GB on every patch. If SlimmerLauncher & GenshinSlimmer saved your SSD, consider buying me a coffee!

<p>
  <a href="https://ko-fi.com/dnullptr"><img src="https://img.shields.io/badge/Ko--fi-ko--fi.com%2Fdnullptr-29ABE0?style=flat-square&logo=kofi&logoColor=white" alt="Ko-fi" /></a>
  <a href="https://paypal.me/dnullptr"><img src="https://img.shields.io/badge/PayPal-paypal.me%2Fdnullptr-00457C?style=flat-square&logo=paypal&logoColor=white" alt="PayPal" /></a>
</p>

---

### Screenshots from v13 (Legacy PowerShell GUI & Terminal)
<img width="1020" height="999" alt="image" src="https://github.com/user-attachments/assets/56c1cc01-2226-4939-91ff-022c06654f66" />
<img width="1218" height="931" alt="image" src="https://github.com/user-attachments/assets/10151893-683f-4237-9f70-4ea2a3895984" />
