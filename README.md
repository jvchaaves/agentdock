<p align="center">
  <img src="docs/img/spy-trio.png" width="420" alt="Three AgentDock spy agents: purple, blue and green">
</p>

<h1 align="center">AgentDock</h1>

<p align="center">
  <b>Run several signed-in copies of your AI apps, side by side, on one Windows PC.</b><br>
  Claude Work and Claude Personal. Two ChatGPTs. A Cursor per client. Each with its own login, chats and settings.
</p>

<p align="center">
  <img src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4" alt="Windows 10 | 11">
  <img src="https://img.shields.io/badge/no%20admin-needed-2ea44f" alt="No admin needed">
  <img src="https://img.shields.io/badge/license-MIT-lightgrey" alt="MIT license">
</p>

<p align="center">
  <img src="docs/img/logos/claude.png" width="36" alt="Claude">&nbsp;&nbsp;
  <img src="docs/img/logos/chatgpt.png" width="36" alt="ChatGPT">&nbsp;&nbsp;
  <img src="docs/img/logos/cursor.png" width="36" alt="Cursor">&nbsp;&nbsp;
  <img src="docs/img/logos/vscode.png" width="36" alt="VS Code">
</p>

---

AgentDock starts **the same installed app** with a private data folder per clone. Nothing is copied or
patched: there is one install of each app, it keeps updating itself, and every clone gets the update.

> Built on [**carllippert/lots_of_agents**](https://github.com/carllippert/lots_of_agents), the original
> macOS app by Carl Lippert. AgentDock is the Windows port, with a new onboarding, a floating picker
> and sign-in routing. Thank you, Carl. 🙏

<p align="center">
  <img src="docs/img/how-it-works.gif" width="800" alt="Press Ctrl+Shift+Space, pick Claude Work, it opens as its own app; sign in through the browser and the login goes back to Claude Work">
</p>

## What you get

- **Floating picker.** Press <kbd>Ctrl</kbd> + <kbd>Shift</kbd> + <kbd>Space</kbd> anywhere, type or press
  <kbd>1</kbd>–<kbd>9</kbd>, and the clone opens. Most used first, with a dot on the ones already open.
- **A shortcut per clone.** Give Claude Work <kbd>Ctrl</kbd> + <kbd>Shift</kbd> + <kbd>1</kbd> and it opens directly.
- **You always know where a login went.** A small notice says *"Login delivered to Claude Work"*.
- **Make each clone yours.** Name, color, icon style (app logo, initial, agent or your own image), black &amp; white, badge, desktop shortcut.
- **Turn on sign-in once.** A short card in the onboarding; after that every browser login goes back to the clone that asked.
- **Lives in the tray.** Starts with Windows (optional) and stays out of the way.
- **English and Português (BR).** Follows your Windows language, or pick one.

## Supported apps

<table>
  <tr>
    <td align="center" width="25%">
      <img src="docs/img/logos/claude.png" width="52" alt=""><br>
      <b>Claude</b><br>
      <sub>Microsoft Store</sub><br><br>
      <img src="https://img.shields.io/badge/tested-%E2%9C%93-2ea44f" alt="tested"><br>
      <sub>own login, chats, settings<br>browser sign-in routed back</sub>
    </td>
    <td align="center" width="25%">
      <img src="docs/img/logos/chatgpt.png" width="52" alt=""><br>
      <b>ChatGPT</b><br>
      <sub>Microsoft Store (Codex desktop)</sub><br><br>
      <img src="https://img.shields.io/badge/tested-%E2%9C%93-2ea44f" alt="tested"><br>
      <sub>own login and Codex session<br>signs in by itself</sub>
    </td>
    <td align="center" width="25%">
      <img src="docs/img/logos/cursor.png" width="52" alt=""><br>
      <b>Cursor</b><br>
      <sub>installer</sub><br><br>
      <img src="https://img.shields.io/badge/should%20work-standard%20flags-3a6ff0" alt="should work"><br>
      <sub>own login, settings<br>and extensions</sub>
    </td>
    <td align="center" width="25%">
      <img src="docs/img/logos/vscode.png" width="52" alt=""><br>
      <b>VS Code</b><br>
      <sub>installer</sub><br><br>
      <img src="https://img.shields.io/badge/should%20work-standard%20flags-3a6ff0" alt="should work"><br>
      <sub>own settings, accounts<br>and extensions</sub>
    </td>
  </tr>
</table>

<p align="center">
  <sub>Also: <b>Windsurf</b> (same flags as VS Code). On the radar:</sub><br>
  <img src="assets/logos/gemini.png" width="22" alt="Gemini" title="Gemini">&nbsp;
  <img src="assets/logos/perplexity.png" width="22" alt="Perplexity" title="Perplexity">&nbsp;
  <img src="assets/logos/kiro.png" width="22" alt="Kiro" title="Kiro">&nbsp;
  <img src="assets/logos/trae.png" width="22" alt="Trae" title="Trae">&nbsp;
  <img src="assets/logos/antigravity.png" width="22" alt="Antigravity" title="Antigravity">&nbsp;
  <img src="assets/logos/devin.png" width="22" alt="Devin" title="Devin">
</p>

<details>
<summary><b>How each app is isolated</b></summary>

| App | How a clone gets its own data |
|---|---|
| Claude | `CLAUDE_USER_DATA_DIR` + `--user-data-dir` |
| ChatGPT | `CODEX_HOME` + `CODEX_ELECTRON_USER_DATA_PATH` + `--user-data-dir` |
| Cursor, VS Code, Windsurf | `--user-data-dir` + `--extensions-dir` |

Tried Cursor, VS Code or Windsurf? Please open an issue and tell us how it went.
</details>

## Install

**Download (easiest):** get `AgentDock-x.y.z.exe` from [Releases](../../releases/latest) and double-click it.
It installs itself for your user (no admin rights), shows up in *Settings > Apps > Installed apps* and opens
the onboarding. Windows 10 or 11. (The `AgentDock-Setup-x.y.z.zip` there does the same with scripts.)

> **"Windows protected your PC"?** AgentDock isn't code-signed yet, so SmartScreen doesn't know it.
> Click **More info → Run anyway**. Everything it does is in this repository; you can also build it
> yourself (below).

**From source:** the build uses the C# compiler that ships with Windows (.NET Framework 4.x), so there's
no Visual Studio, .NET SDK or admin rights involved.

```powershell
git clone https://github.com/jvchaaves/agentdock.git
cd agentdock
powershell -ExecutionPolicy Bypass -File scripts\install.ps1
```

It builds `dist\AgentDock.exe`, installs it to `%LOCALAPPDATA%\AgentDock\app\`, adds **AgentDock** to the
Start menu and opens the onboarding.

> **Installing from a terminal inside a Store app?** (for example the terminal of the Claude desktop
> app) Windows sandboxes what those terminals write to AppData and the registry, so an install made
> there would be invisible to Explorer and your browser. The installer detects this and finishes the
> install through Explorer automatically.

### macOS (preview)

The Mac version lives in [`mac/`](mac/) (SwiftUI, macOS 14+) and has the same experience: menu bar app,
picker on <kbd>⌃</kbd> <kbd>⇧</kbd> <kbd>Space</kbd>, onboarding, clone manager, a shortcut per clone, icon looks, EN/PT-BR,
light and dark. Each clone is its own app in `~/Applications` (Dock, ⌘-Tab, Spotlight), so a browser sign-in
goes back to the clone you opened last without any setup.

It isn't released yet (no signed/notarized build). To try it, on a Mac with Xcode or the Command Line Tools:

```sh
cd mac && ./scripts/build-app.sh && open "dist/AgentDock.app"
```

Every push builds it on GitHub's Macs, runs the tests, renders the screens and keeps a universal
`AgentDock-<version>.dmg` as an artifact of the run ([macOS build](../../actions/workflows/mac.yml)).
That DMG isn't notarized, so macOS blocks it the first time: drag AgentDock to Applications, open it
once, then go to **System Settings › Privacy & Security** and click **Open Anyway** (since macOS 15,
right-click › Open no longer gets past this). Notes from the first run on a real Mac:
[docs/mac-real-test.md](docs/mac-real-test.md).

A clone can also get its own environment variables through `"environment"` in
`~/Library/Application Support/AgentDock/profiles.json` (`~` means your home), for example
`{"CLAUDE_CONFIG_DIR": "~/.claude-work"}` so Claude Code inside that clone uses another account.
## Use

1. **Onboarding:** say hi to the agents, pick an app, make the clone yours, choose a shortcut.
2. **Turn on sign-in** when asked: Windows shows *"How do you want to open this?"*, pick
   **"Claude · pick account"** and **Always**. Done once per app.
3. Open clones from the picker (<kbd>Ctrl</kbd> + <kbd>Shift</kbd> + <kbd>Space</kbd>), the Start menu,
   the taskbar or the desktop.
4. **Manage clones** (tray icon → picker → *Manage*): rename, recolor, change the icon, see which
   clones are open, delete.

Command line, for scripts:

```powershell
$ad = "$env:LOCALAPPDATA\AgentDock\app\AgentDock.exe"
& $ad --list
& $ad --create claude Work --color "#FF453A" --desktop
& $ad --edit <clone-id> --name Client --color "#34C759"
& $ad --launch <clone-id>
& $ad --remove <clone-id> [--delete-data]
```

## How it works

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/img/architecture-dark.svg">
  <img src="docs/img/architecture-light.svg" width="960" alt="Opening a clone: you press the shortcut, AgentDock's launcher starts the one installed Claude with a separate data folder per clone (Work, Personal) and gives each its own taskbar button. Signing in: the browser answers with a claude:// link, Windows hands it to 'Claude · pick account', AgentDock checks which clone opened the browser and hands the login to Claude Work, with a notice.">
</picture>

| Isolated per clone | Shared |
|---|---|
| Account login, chats, settings, extensions | The installed app and its updates |
| (ChatGPT) `CODEX_HOME` session state | Your files, git, SSH, shell |

<details>
<summary><b>Data folders</b></summary>

```text
%LOCALAPPDATA%\AgentDock\
  profiles.json               catalog of clones
  settings.json               shortcut, language, start with Windows
  Clones\<app>-<name>\
    user-data\                Electron profile (login, chats, settings)
    extensions\               (Cursor / VS Code / Windsurf)
    codex-home\               (ChatGPT)
%USERPROFILE%\.agentdock\icons\  clone icons (outside AppData on purpose, see below)
```
</details>

<details>
<summary><b>Own taskbar button per clone</b></summary>

Windows groups taskbar buttons by AppUserModelID, and a Store app always runs under its package's ID,
so every clone would stack on the official button. AgentDock gives each clone its own ID
(`AgentDock.Clone.claude.work.<icon-hash>`):

1. The clone's Start menu shortcut carries that ID.
2. `AgentDock.exe --launch` stays running as a small windowless watcher while the clone is open and sets
   the ID, relaunch command, name and icon on each of the clone's windows.

The icon must live **outside AppData** (Store apps see AppData through file-system virtualization, so
the taskbar would show a blank page), and the ID ends with a hash of the icon because the taskbar
caches icons per ID.
</details>

<details>
<summary><b>Sign-in routing</b></summary>

Claude, ChatGPT and Cursor finish a browser sign-in with a link like `claude://…`. Windows normally
sends it to the original app, so a clone never hears back. AgentDock adds one entry per app to the
*"How do you want to open this?"* list (**"Claude · pick account"**, with Claude's own icon). When a
link arrives, it checks which clone opened the browser for a sign-in in the last few minutes (from
that clone's own log) and hands the link to it. If no clone asked, it shows *"Sign in with which
agent?"*. The link is passed along on your PC only; nothing is read, stored or sent anywhere.
</details>

<details>
<summary><b>How a Claude clone keeps its own data</b></summary>

Claude puts its data in `%LOCALAPPDATA%\Claude-Data` unless `CLAUDE_USER_DATA_DIR` is set; with it, the
app keeps the folder given in `--user-data-dir`. AgentDock sets both, so each clone runs as a separate
instance on its own folder. `%LOCALAPPDATA%` itself is left alone on purpose: everything the clone
opens inherits it, and changing it made the browser start on a blank profile during sign-in.
</details>

<details>
<summary><b>Differences from the macOS original</b></summary>

- **No app bundle copies.** On macOS each clone is a real `.app` with its own bundle ID. On Windows a
  clone is a shortcut plus the small watcher above. The official app is never copied or modified.
- The macOS **full-home overlay** maps to the per-app environment variables above. Cursor's `~/.cursor`
  (user rules, skills) stays shared between Cursor clones.
- New here: onboarding, floating picker, clone styles, sign-in routing. The macOS version in `mac/` has them
  too (preview).
</details>

## Releasing a new version

Releases are built by GitHub Actions ([.github/workflows/release.yml](.github/workflows/release.yml)) from the
tagged commit, never from a local machine:

1. Bump `AssemblyVersion` and `AssemblyFileVersion` in [src/Program.cs](src/Program.cs) (e.g. `1.0.1.0`) and commit.
2. Tag and push: `git tag v1.0.1` then `git push origin v1.0.1`.
3. The workflow builds, checks the tag matches the app version, and publishes **AgentDock 1.0.1** with the zip.

Every push to `main` and every pull request also builds, and keeps the zip as a workflow artifact.

## Uninstall

**Settings > Apps > Installed apps > AgentDock > Uninstall**, or from a terminal:

```powershell
& "$env:LOCALAPPDATA\AgentDock\app\AgentDock.exe" --uninstall                    # keeps clone data
& "$env:LOCALAPPDATA\AgentDock\app\AgentDock.exe" --uninstall --delete-clones    # also deletes logins and chats
```

Removes the app, shortcuts, sign-in handler and startup entry. Claude, ChatGPT and Cursor stay installed.

## Privacy

Runs only on your PC. No network calls, no analytics, no accounts.

## Code signing policy

Releases aren't code-signed yet; AgentDock has applied to the SignPath Foundation program. Once approved:
*Free code signing provided by [SignPath.io](https://signpath.io/), certificate by [SignPath Foundation](https://signpath.org/).*
Roles, what gets signed, privacy and system changes: see [CODE_SIGNING.md](CODE_SIGNING.md).

## Credits

- [**lots_of_agents**](https://github.com/carllippert/lots_of_agents) by Carl Lippert: the original idea and
  macOS app this project is built on.
- App logos belong to their owners and are used only to identify the apps. AgentDock isn't affiliated
  with Anthropic, OpenAI, Anysphere, Microsoft or Codeium.

## License

[MIT](LICENSE), same as the original project.
