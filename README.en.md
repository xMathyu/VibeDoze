# VibeDoze

*[Leer en español](README.md)*

Windows tray app that **keeps your laptop awake while Claude Code or Codex are working**, even with the lid closed, and puts it to sleep when they finish. It includes *Keep active*, which keeps the screen on and your Teams status on Available like Caffeine, plus thermal and battery protection so it doesn't overheat inside a bag.

It works with the VS Code extension, Cursor, Windsurf, Antigravity, JetBrains and any terminal (the `claude` or `codex` CLI), and also with agents installed on a server you reach over SSH, like an EC2 instance.

The app is in English and Spanish: it starts in your Windows display language and you can change it in *Settings → General → Language*.

<p align="center">
  <img src="docs/panel-light.png" width="300" alt="VibeDoze panel in light mode">
  &nbsp;
  <img src="docs/panel-dark.png" width="300" alt="VibeDoze panel in dark mode">
</p>

## What it does

| Feature | Details |
|---|---|
| **Agent detection** | Claude Code and Codex, each with its own switch. Shows every session with its IDE or terminal, the project and its state (working, waiting for permission, done). |
| **Lid open** | While an agent works, the screen turns off as you set it, but the laptop doesn't sleep. If you'd rather keep the screen on, turn on *Settings → Lid & power → Keep the screen on*. |
| **Lid closed** | While an agent works, closing the lid doesn't put the laptop to sleep. When it finishes (plus a grace period you choose), the laptop goes to sleep on its own. If you put it to sleep yourself (power button or *Start → Sleep*), it sleeps anyway even if an agent is working: VibeDoze stops keeping it awake and the Slash light stays off until you use it again. |
| **Slash light** | On ROG laptops with a Slash bar on the lid (Zephyrus G14 and G16 from 2024; on other laptops it doesn't show up or touch anything), the bar becomes a status light: off while you use the laptop and, with the lid closed, a light running along it while an agent works, a double blink when it needs your answer and a slow breath when it's done. It also works on battery. Try it in *Settings → Lid & power → Try it*. If you'd rather see your Armoury Crate animation with the lid open, turn off *Off while you use the laptop*; quitting VibeDoze brings it back too. |
| **Keep active** | Like Caffeine: after a minute without keyboard or mouse it presses F15, a key no app uses, so the screen doesn't turn off or lock and Teams, Slack and similar apps show you as Available. While it's on, closing the lid doesn't put the laptop to sleep. Choose how long it lasts (15 min, 30 min, 1 h, 2 h, 4 h, 8 h or a custom value): that time runs out even if Claude finishes earlier. *No limit* turns off when Claude finishes. Once it's off, the laptop sleeps as usual again (right away with the lid closed). If the laptop sleeps before that, it turns off too. With the lid closed it also presses F15, so Teams keeps showing you as Available, and if you use an external monitor it stays on. If you turn off **Screen on**, it only keeps the laptop from sleeping: the screen turns off as set in Windows and it doesn't press F15, so Teams may show you as Away. Use it to leave the laptop available to Claude from your phone for hours (`claude remote-control`). |
| **Thermal protection** | Reads Windows' ACPI thermal sensors (no admin needed). As soon as the temperature reaches or passes the limit (80 °C by default), it puts the laptop to sleep or hibernates it, with no waiting. If Windows is already putting it to sleep (for example, when you close the lid), it gives it 75 s to fall asleep, because a sleeping laptop cools down. If with the lid closed sleep doesn't start within 75 s, it hibernates. With the lid open it warns you 30 s before; if you choose *Ignore*, the protection pauses for 15 min or until you close the lid, whichever comes first. While agents are working or the lid is closed, the log records the temperature every minute. By default it **only acts on battery**: plugged in, running hot is normal (charging, gaming, agents running). You can change this with "Only on battery". |
| **Low battery** | Below the percentage you choose, it stops keeping the laptop awake and, if the lid is closed, puts it to sleep. |
| **Agents over SSH** | Claude Code or Codex installed on a server (an EC2 instance, for example) that you reach over SSH from the laptop: their hooks arrive through the same SSH tunnel. See [Agents on a server over SSH](#agents-on-a-server-over-ssh). |
| **Paperclip** | The agents of a [Paperclip](https://github.com/paperclipai/paperclip) running on the laptop, inside WSL or Docker too. See [Paperclip agents](#paperclip-agents). |

## Download

**[⬇ Download VibeDoze.exe](https://github.com/xMathyu/VibeDoze/releases/latest/download/VibeDoze.exe)** (Windows 10/11 x64; every version is in [Releases](https://github.com/xMathyu/VibeDoze/releases))

It's a single self-contained executable: you don't need to install .NET or have admin rights.

1. Save it anywhere (for example, `%LOCALAPPDATA%\Programs\VibeDoze`) and open it.
2. The executable isn't signed, so Windows SmartScreen may warn you. Choose *More info → Run anyway*.
3. Open **Settings** from the panel. In *General*, turn on **Start with Windows** and, in *Agents → Precise detection (hooks)*, press **Turn on** for Claude Code and Codex.

### Automatic updates

VibeDoze checks this repo's [Releases](https://github.com/xMathyu/VibeDoze/releases) 2 minutes after it starts and then every 6 hours.

- If there's a new version, it downloads it in the background (`VibeDoze.zip`, which is lighter) and checks the `.exe` against `VibeDoze.exe.sha256`. If it doesn't match, it throws it away.
- It installs it on its own once 2 minutes have passed with no agents working and no changes applied to the lid. That way it never restarts in the middle of a session.
- `VibeDoze.Hook.exe` swaps the executable once VibeDoze has closed. If anything fails, it keeps the previous executable and opens it again.
- In *Settings → Updates* you can check or install right away, or turn off *Update automatically*. The source repository is set with `UpdateRepository` in `settings.json`.

To publish a new version:

```powershell
git tag v1.2.0
git push origin v1.2.0
```

GitHub Actions builds and attaches `VibeDoze.exe`, `VibeDoze.zip` and `VibeDoze.exe.sha256` to the release. Installed copies update themselves.

## Install from source

Requirements: Windows 10/11 x64. You don't need admin rights.

```powershell
.\install.ps1 -Hooks all     # builds if needed, installs, turns on hooks and opens the app
```

- It installs to `%LOCALAPPDATA%\Programs\VibeDoze` and creates a Start menu shortcut.
- It registers itself to start with Windows. Use `-NoStartup` if you don't want that.
- `-Hooks claude|codex|all|none` turns on precise detection. You can also turn it on later from the panel.
- Building needs the .NET 10 SDK. `.\build.ps1 -InstallSdk` installs it in your profile if you don't have it. The result is `dist\VibeDoze.exe`, a single self-contained executable.

Windows 11 hides new tray icons. To pin VibeDoze's, go to *Settings → Personalization → Taskbar → Other system tray icons*.

## Usage

- **Left-click** the icon to open the panel: status, sessions, *Keep active* and protections. It follows Windows' light or dark theme.
- **Right-click** turns VibeDoze on or pauses it, without opening any menu. While paused, the icon looks dimmed.
- **Settings** (at the bottom of the panel) opens the window with every option, grouped into General, Agents, Lid & power, Keep active, Protection and Updates. The interface language is in *General → Language*.

<p align="center">
  <img src="docs/settings-agents-light.png" width="640" alt="Settings: agents and hooks">
</p>

The tray icon is a monochrome coffee cup that matches the taskbar (white on the dark theme, graphite on the light one):

<p align="center"><img src="docs/tray-icons.png" alt="Tray icons"></p>

| Icon | State |
|---|---|
| Cup without steam | Idle, waiting for an agent to work |
| Cup with steam and a green dot | Keeping awake |
| Cup with an amber dot | On hold after an automatic sleep, or countdown |
| Cup with steam and a red dot | Thermal alert |
| Dimmed cup | Paused |

If the temperature reaches the limit with the screen on, a 30 s countdown shows up:

<p align="center"><img src="docs/countdown-light.png" width="300" alt="Countdown"></p>

## How it knows an agent is working

1. **Processes.** It looks for `claude.exe` (native CLI and extensions), `node … @anthropic-ai/claude-code`, `codex.exe` (the CLI and the extension's `app-server`) and `node … @openai/codex`. It leaves out Claude Desktop. It also tells where each agent runs: VS Code, Cursor, Windows Terminal and others.
2. **Hooks (recommended).** Every agent event arrives instantly over a *named pipe* through `VibeDoze.Hook.exe`, a 21 KB helper that runs in the background (`async`) and never slows the agent down.
   - `UserPromptSubmit` / `PostToolUse` → working
   - `PermissionRequest` / permission `Notification` → waiting
   - `Stop` / `StopFailure` / `Interrupt` → done
   - `SubagentStart` … `SubagentStop` → a subagent is working (Claude Code). It counts even if the main agent already finished its turn and left it running in the background. Claude Code's internal helpers (prompt suggestions, `/btw`) don't count.
   - `SessionEnd` → closed
3. **CPU (fallback without hooks).** If the agent's process tree uses more than ~1.5% of a core for about 9 s in a row, it counts as working. Short spikes and each process's first minute, its startup, don't count. Since the model can "think" without using CPU, the minimum grace period in this mode is 5 min.
   - The Codex extension (VS Code, Cursor…) starts its `app-server` with every editor window, even if you don't use it, and its CPU follows the interface (startup, opening the panel, refreshes), not the turns. That's why it's only detected with hooks: without them it shows as *no hooks* and doesn't keep the laptop awake.

Notes on hooks:

- **Claude Code**: they're added to `~/.claude/settings.json` without touching your other settings or hooks, and a `settings.json.vibedoze-backup` copy is saved. The file's `//` comments aren't kept when it's rewritten; they're in the backup. They apply to **new** sessions.
- **Codex**: they're written to `~/.codex/hooks.json`. Codex requires **approving new hooks once**, with `/hooks` in the CLI or in the extension's hooks settings. They work even if you use Codex's Windows sandbox (`[windows] sandbox = "elevated"`). VibeDoze doesn't touch your `notify`.
- If a turn is interrupted without notice, it counts as finished after 10 min without signs of life (`HookStaleMinutes`). The same goes for a subagent whose `SubagentStop` never arrives.

## Agents on a server over SSH

If Claude Code or Codex run on another machine (an EC2 instance, a server) and you connect over SSH, the laptop only has `ssh.exe`. VibeDoze can't see the agent's process, and the hooks run on the server. That's what *Settings → Agents → Agents on a server (SSH)* is for:

1. Turn on **Receive their hooks over SSH**. VibeDoze listens on `127.0.0.1:47811`, only on the laptop.
2. In your `~/.ssh/config` (`C:\Users\<you>\.ssh\config`), add the line Settings shows under the server's `Host`, and connect again:

   ```
   Host my-ec2
       HostName ec2-xx-xx-xx-xx.compute.amazonaws.com
       User ec2-user
       RemoteForward 47811 127.0.0.1:47811
   ```

   Without `~/.ssh/config`, `ssh -R 47811:127.0.0.1:47811 ec2-user@server` works. VS Code Remote-SSH uses the same file, so it works with the extension too.
3. With that connection open, paste on the server the command the **Copy** button copies (it carries a token):

   ```sh
   curl -fsS "http://127.0.0.1:47811/setup?token=…" | sh
   ```

   It creates `~/.vibedoze` (the settings and `hook.sh`) and adds the hooks to `~/.claude/settings.json`, and to `~/.codex/hooks.json` if it exists, without touching the rest. It uses `python3`, which comes with EC2 images. It applies to **new** `claude` sessions.

In the panel, each session shows the server's name and *SSH*. The name is the server's `hostname`; for another one, install with `… | VIBEDOZE_NAME=my-ec2 sh`. To remove it: `… | sh -s -- remove`.

How it behaves:

- Each hook is a `curl` of about 30 ms, in the background. With no tunnel (SSH closed) it fails instantly and the agent carries on as usual.
- Over SSH there's no CPU to measure. No hook arrives either between when you answer a permission prompt and the end of that tool. So if you use the laptop's keyboard or mouse after the agent asked for permission, VibeDoze takes it as answered and counts it as working.
- If the SSH connection drops, the notices stop arriving and the turn counts as finished after 10 min (`HookStaleMinutes`). If `claude` runs directly in the SSH session, it dies with it; with **tmux** or `screen` on the server, the agent keeps going even if the laptop sleeps.
- If you open several connections to the same server, the first one opens the tunnel. The others warn `remote port forwarding failed`, which is harmless, and their sessions use that same tunnel while the first one stays open.
- To test the tunnel from the server: `curl http://127.0.0.1:47811/ping`.

## Paperclip agents

Paperclip launches its agents on its own, often inside WSL or Docker, where VibeDoze can't see the processes or receive the hooks. So it asks Paperclip directly, every 5 seconds, which agents are working:

1. In *Settings → Agents → Paperclip*, turn on **Watch Paperclip**.
2. Press **Connect** and approve the access on the Paperclip page that opens in the browser. You only need to do it once.

In the panel, each working agent shows up as *Paperclip · CEO*, with the name of its company.

- A task in progress counts as work. If the agent is waiting for your answer, or its task is queued, the laptop can sleep. Paperclip's scheduled tasks don't run while it sleeps either.
- A task that shows no sign of life for 30 min counts as finished (`HookHardCapMinutes`).
- It only connects to `127.0.0.1`, on port 3100. For another port, change `PaperclipPort`.
- Paperclip has no read-only keys. VibeDoze's key acts as your user, without instance admin rights, and VibeDoze only uses it to check on the agents and to renew it. It's stored encrypted for your Windows user, expires after 30 days and renews itself. **Disconnect** revokes it.
- If Paperclip runs in WSL without sign-in (`local_trusted`), it refuses connections from Windows. Use its `authenticated` mode.

## Lid closed and Modern Standby

To keep working with the lid closed, VibeDoze temporarily changes the *"When I close the lid"* action to *"Do nothing"* in **all** your power plans. That also covers the case where the manufacturer's app switches plans (Silent, Turbo…). It undoes it when the agents finish.

On laptops with Modern Standby, while an agent works, it also sets *"Sleep after"* to *"Never"* in all your plans. On those laptops asking Windows not to sleep isn't enough: when that time runs out it goes to standby anyway, even with the lid open, and on battery it overrides the request 5 minutes later. The screen still turns off as you set it.

Both changes **are always restored**, even if the app closes abruptly:

- The original values are saved to `state.json` before changing them.
- A *watchdog* (about 15 MB) restores them if VibeDoze dies.
- When you sign in, the app restores anything left pending.
- When shutting down or signing out, Windows tells the app and it restores them too.

The **Slash light** follows the same rule: before animating it, VibeDoze saves the bar's animation, brightness and settings to `state.json`, and when it's done it writes them back exactly as they were. To be visible with the lid closed and on battery it turns those options on while it lasts, and then leaves them as you have them in Armoury Crate. To turn it off while you use the laptop it uses Armoury Crate's same master switch; `VibeDoze.exe restore-lid` (and quitting the app) turns it back on.

Many modern laptops use **Modern Standby (S0)**; `powercfg /a` tells you whether yours is one of them. On those, Windows doesn't allow "sleep now" through the API with the screen off. When an agent finishes with the lid closed, VibeDoze temporarily lowers *"Sleep after"* to 1 minute so Windows goes to standby by itself, and restores the value on wake. If the laptop is still on after 2½ minutes (for example, because another app keeps it awake), it **hibernates** it. With the lid open, "sleep" turns the screen off, which is what triggers Modern Standby.

## Files

| Path | Contents |
|---|---|
| `%LOCALAPPDATA%\Programs\VibeDoze\VibeDoze.exe` | The app |
| `%LOCALAPPDATA%\VibeDoze\bin\VibeDoze.Hook.exe` | Hook helper and watchdog (the app extracts it) |
| `%LOCALAPPDATA%\VibeDoze\vibedoze.log` | Log of what it did: lid changes, power actions, state changes (in Spanish) |
| `%LOCALAPPDATA%\VibeDoze\state.json` | Original values while a change is applied |
| `%LOCALAPPDATA%\VibeDoze\update\` | New version already downloaded and checked, waiting to be installed |
| `%APPDATA%\VibeDoze\settings.json` | Settings |

Advanced settings, only editable in `settings.json` (*Settings → General → Advanced settings*):

| Key | Default | What it does |
|---|---|---|
| `Language` | `auto` | Interface language: `auto` (Windows'), `en` or `es`. Also in *Settings → General → Language* |
| `CpuActiveThresholdPercent` | `1.5` | % of a core that counts as "working" |
| `CpuOnlyMinGraceMinutes` | `5` | Minimum grace period without hooks |
| `HookStaleMinutes` | `10` | Turn with no signs of life (hooks or CPU) → finished |
| `HookHardCapMinutes` | `30` | Turn with no hook at all → finished, even with CPU |
| `UpdateRepository` | `xMathyu/VibeDoze` | Which GitHub repo updates come from |
| `WatchOthers` / `OtherAgents` | `false` | Watches other agents by exe name (`opencode`, `aider`) or command fragment (`@google/gemini-cli`) |
| `RemotePort` | `47811` | Port for the hooks over SSH: the same number on both sides of the `RemoteForward` |
| `RemoteToken` | (generated) | Every hook on the server sends it; if you delete it, a new one is generated and you need to reinstall on the server |
| `PaperclipPort` | `3100` | Paperclip's port on this laptop |

## Command line

```text
VibeDoze.exe                       opens the app (or its panel if it's already open)
VibeDoze.exe --background          starts in the tray only
VibeDoze.exe --quit                closes the running instance
VibeDoze.exe restore-lid           restores the lid action, idle sleep and the Slash light
VibeDoze.exe slash-preview         shows the Slash light animations (~13 s) and leaves it as it was
VibeDoze.exe install-hooks [claude|codex|all]
VibeDoze.exe uninstall-hooks [claude|codex|all]
VibeDoze.exe snapshot [folder] [light|dark] [es|en]
                                   saves PNG captures of the panel, settings, countdown and icons
```

## Troubleshooting

- **The laptop doesn't sleep when you close the lid, even with no agents.** Check *Settings → General → Diagnostics → Closing the lid, right now*. Run `VibeDoze.exe restore-lid`, or restore it by hand: `powercfg /setacvalueindex SCHEME_CURRENT SUB_BUTTONS LIDACTION 1` and `powercfg /setdcvalueindex SCHEME_CURRENT SUB_BUTTONS LIDACTION 1`.
- **The laptop no longer sleeps on its own when idle, even with no agents.** Run `VibeDoze.exe restore-lid`, or check the sleep time in *Settings → System → Power & battery*.
- **Codex shows "detected by CPU" with the hooks installed.** Approve the hooks in Codex (`/hooks`).
- **Codex in VS Code doesn't keep the laptop awake.** The extension is only detected with hooks: turn them on in *Settings → Agents* and approve them in Codex.
- **What is it doing?** Open the *Activity log* in *Settings → General → Diagnostics*. In an admin console, `powercfg /requests` shows `VibeDoze: Claude Code working` while it keeps the laptop awake.

## Uninstall

```powershell
.\install.ps1 -Uninstall
```

It removes the hooks, the startup entry, the shortcut and the files, and leaves the lid action as it was.

If you used the downloaded `.exe`, run `VibeDoze.exe uninstall-hooks` (or press **Remove** in *Settings → Agents*), turn off *Start with Windows*, quit the app and delete the exe and the `%LOCALAPPDATA%\VibeDoze` and `%APPDATA%\VibeDoze` folders.

## Structure

```text
src/VibeDoze/           WPF app (.NET 10, self-contained)
  Core/Engine.cs          main logic: awake, lid, keep active, thermal, battery
  Core/PowerController.cs power requests, lid action, sleep/hibernate
  Core/AgentScanner.cs    agent detection by processes and CPU
  Core/AgentTracker.cs    per-session state (hooks + CPU)
  Core/Hooks.cs           named pipe server and helper
  Core/Integrations.cs    install/remove Claude Code and Codex hooks; start with Windows
  Core/ThermalMonitor.cs  ACPI thermal sensors (PDH counters)
  Core/SlashLight.cs      Slash bar animation (ROG) over HID and its restore
  Core/Loc.cs             interface language (Spanish / English)
  UI/                     panel, settings, countdown, tray icon, light/dark theme
scripts/make-icon.ps1   generates the app icon (Assets/VibeDoze.ico)
docs/                   README captures (VibeDoze.exe snapshot)
src/VibeDoze.Hook/      Hook helper and watchdog (.NET Framework 4.8, 21 KB)
```
