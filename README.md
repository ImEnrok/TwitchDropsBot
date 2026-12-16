# TwitchDropsBot

> [!IMPORTANT]
> **Version 1.3.0** - a major feature update for the desktop app and Console.
>
> **Highlights:**
> - **Rebuilt inventory**: `In progress` / `Earned` / `Game events` tree with progress, search, status filters, `Ready to claim` / `Claimed`, fast first render and preserved expansion/scroll.
> - **Control center**: tray menu with account statuses, pause/resume and refresh; pause and daily schedule; dark Twitch theme; English/Russian UI; opt-in hotkeys with a Settings section.
> - **Notifications**: Discord, Telegram and generic webhook, event toggles, persistent dedupe and anti-spam, condensed mode.
> - **Accounts and rewards**: add/disable/enable/remove/re-login (remove moved to Settings > Accounts), preferred and manual channels, reward history with codes and CSV export, profile backup/restore and full backup.
> - **Reliability**: atomic `config.json` with `.bak`, working Reload/Stop, token-expiry handling, claim confirmation through Inventory, typed GQL retries/backoff, watch-stall canary, HLS segment fixes, accurate channel campaign checks and game aliases.
> - **Updates and deployment**: in-app update check with SHA-256 verified installer, unified release workflow with checksums, headless Console flags, Docker image and GHCR workflow.
> - **Logs**: debug (`DBG`) messages are hidden in the account log tab by default; enable **Show debug messages in the account log tab** in Settings > General when needed (log files still keep full details).
>
> **Custom build of TwitchDropsBot** (MIT License).
>
> **Added in this build:**
> - **Inventory fallback** - accounts whose `ViewerDropsDashboard` returns an empty campaigns list (while their campaigns are still visible in the Inventory) are now handled: the bot watches in-progress campaigns taken from the Inventory instead of stopping with *"NoBroadcasterOrNoCampaignLeft"*.
> - **Null-safe campaign details** - `DropCampaignDetails` returning `null` no longer breaks broadcaster selection.
> - **Game name fallback** for Inventory campaigns (proper game name in logs and UI).
> - **Auto-seeding & discovery** - the bot finds live streams of favourite games with drops enabled (game directory + `DROPS_ENABLED` filter) and starts campaigns by watching briefly, so they appear in the Inventory and can be farmed normally. Runs both when there is nothing to watch and proactively while watching, so brand new campaigns of favourite games are picked up automatically.
> - **Priority list actually works** - the leftover "custom sort" that re-sorted campaigns by end date (overriding the favourite order from the config) is removed, so the bot follows your priority list. Campaigns with no progress yet are started automatically (with a 1-hour backoff on failed attempts).
> - Includes the **watch-time fix** (PR #48) - stream segments are requested while watching, so Twitch counts watch time again.
> - **Working "Add New Account" button** - the device-code login now uses the SMARTBOX (Android TV) client id, since Twitch disabled it for the Android app client id (issue #42). Note: accounts added this way receive SMARTBOX-bound tokens - they see campaigns through the drops Inventory (handled by the Inventory fallback above); pre-existing Android-bound tokens keep the full campaign list. Polling window extended to 20 minutes.
>
> **Ready-to-use Windows build**: [Releases](https://github.com/ImEnrok/TwitchDropsBot/releases). The archive also includes `Add-TwitchAccount.cmd` - a standalone helper for the same device-flow login (useful without opening the app).

This project is inspired by [TwitchDropsMiner](https://github.com/DevilXD/TwitchDropsMiner/). I used it on Linux but faced several compatibility issues, so I decided to create my own solution.

The main goal of this project is to help users claim their Twitch and Kick drops when they are unable to watch streams. For example, in Europe, some drops are hard to get because they require watching American streams late at night (e.g., Rust).

> [!WARNING]  
> This bot is still a work in progress. Sometimes it may fail to collect drops due to frequent updates to Twitch's backend.

## Features
- [x] Support for Twitch and Kick **Campaigns** (Rust) and Twitch **Reward Campaigns** (Minecraft items)
- [x] Manage multiple Twitch and Kick accounts
- [x] Priority list
- [x] Discord Webhook support
- [x] Easy GQL updates using [Postman](https://www.postman.com/) _(see the Postman section)_

### GUI Version (Only for Twitch)

- [x] Tray icon
- [x] Manage your priority list
- [x] Inventory section showing your inventory and current campaigns
- [x] Button to add new accounts

### Hotkeys (desktop UI)
Hotkeys are disabled by default. Open **Settings**, go to **Hotkeys**, and press **Activate hotkeys**; the same section lists every shortcut. Hotkeys work while the bot window is active:
- `F5` - refresh the active account inventory
- `Ctrl+F` - focus inventory search
- `Ctrl+1` ... `Ctrl+9` - switch to account tab 1-9
- `Esc` - minimize the window to tray

### Console Version

- [x] Fully functional!
- [x] Add account feature (start the console with the parameter `--add-account`)

## Getting Started

### Docker

Prebuilt images are published to `ghcr.io/imenrok/twitchdropsbot`. The `:latest` tag is updated from validated stable version tags and `master`; prerelease tags and manual builds publish only their own version or SHA tags. Every image publish runs the Core tests first and is serialized to avoid tag races. You can also build the image locally with the root `Dockerfile` and `docker-compose.yml`:

```bash
docker compose build
```

The compose file mounts `./config` to `/app/Configuration` and `./logs` to `/app/logs`, enables container mode, and defines a healthcheck for `/app/logs/status.json`.

Add an account once (Twitch or Kick):
```bash
docker compose run --rm twitchdropsbot --add-account --platform twitch
# or
docker compose run --rm twitchdropsbot --add-account --platform kick
```

`--platform` makes account setup a one-shot command: it authenticates once and exits without asking "add another?". Without `--platform`, `--add-account` stays interactive. The `ADD_ACCOUNT=true` environment variable works like `--add-account`.

Start the bot in the background:
```bash
docker compose up -d
```

Useful console flags (they also work through compose, for example `docker compose run --rm twitchdropsbot --list-accounts`):
- `--list-accounts` prints configured accounts (platform, login, id, enabled) without tokens and exits.
- `--doctor` checks config readability, duplicate accounts, and log directory writability, then exits with `0` or `1`.
- `--status-json <path>` writes a secret-free status snapshot atomically every 15 seconds, on account state changes, and on shutdown. The image default command writes it to `/app/logs/status.json`; the healthcheck requires the file to be non-empty and updated within the last 5 minutes.

Environment variables:
- `INSIDE_DOCKER=true` stores config in `/app/Configuration`.
- `CONFIG_DIR` overrides the config directory; `LOGS_DIR` overrides the log directory (defaults to `/app/logs` inside the container).
- `PUPPETEER_EXECUTABLE_PATH=/usr/bin/chromium` and `HOME=/app` are set in the image.
- `ADD_ACCOUNT=false` is the compose default.

The entrypoint runs as root only long enough to make `/app/Configuration` and `/app/logs` writable for the unprivileged app user (UID 1654), then drops privileges with `setpriv` and runs under `tini` for graceful SIGTERM/SIGINT shutdown. If you see `Access to the path '/app/Configuration/config.json' is denied.` or an empty logs folder with host bind mounts, fix ownership of `./config` and `./logs` on the host (for example `chown -R 1654:1654 config logs`). Keep config files private: they contain account tokens and are never included in status output or account listings.

### Compiled Version

Whenever a new version is ready, it is published on the [Releases](https://github.com/ImEnrok/TwitchDropsBot/releases) page.

Every release includes a `SHA256SUMS.txt` file with SHA-256 checksums for all archives. Builds triggered manually from a development branch are published as prereleases (version `0.0.0-dev`) and are not offered as stable updates.

Release tags must be numeric versions with 2 to 4 numeric parts, optionally prefixed with `v`, `c` or `release-` (for example `1.3.0`, `v1.3.0`, `c1.3.0` or `release-1.3.0`) and may include a prerelease suffix such as `1.4.0-beta.1` or `v1.4.0-rc.1`. The release workflow derives the build version from the tag, so the version shown by the app matches the tag used by the update checker. Tags with a prerelease suffix are published as GitHub prereleases, and the update checker ignores prerelease tags even if a release was not flagged as prerelease. Unsupported tag formats fail the workflow before publishing.

#### In-app updates (Windows)

The WinForms app can check for updates in **Settings > Updates**. After the startup check is enabled (`CheckForUpdatesOnStartup` in `config.json`), the app shows a tray notification when a newer stable release is available.

- **Check for updates** asks the GitHub Releases API for the latest stable release and compares its version with the installed app version.
- **Download and install** downloads the WinForms x64 zip into `%TEMP%\TwitchDropsBot\update-<tag>`, verifies its SHA-256 checksum against `SHA256SUMS.txt` when the release provides one, checks the archive for unsafe paths and extracts it to a staging folder.
- After confirmation, the app closes and a hidden helper script waits for it to exit, copies the new files with `robocopy` while excluding `config.json*`, `*.bak` and `logs`, and restarts the app. Update steps are written to `update.log` in the temporary update folder.
- If no checksum file is published, the app shows a Yes/No warning (default **No**) before installing; choosing **No** cancels the update and removes the downloaded temporary files. The **Open release page** button opens the GitHub release page for manual download.

#### Installing msquic

Msquic is needed to run the app since Kick need HTTP version 3.0 to work. 

Installation example for debian 12:
```bash
sudo apt update && sudo apt install -y curl gnupg apt-transport-https ca-certificates && \
curl -sSL https://packages.microsoft.com/config/debian/12/packages-microsoft-prod.deb -o packages-microsoft-prod.deb && \
sudo dpkg -i packages-microsoft-prod.deb && rm packages-microsoft-prod.deb && \
sudo apt update && sudo apt install -y libmsquic
```
see [here](https://learn.microsoft.com/en-us/linux/packages) if you want more information about linux packages

#### Usage

1. Download the bot.
2. Launch the bot.
3. Log in.
4. Close the bot.
5. Update the config file.
6. Relaunch the bot.
7. You're done!

#### Updates

1. Download the bot.
2. Copy and paste your config file.
3. You're done!

## Postman

Twitch frequently changes the hashes for GQL operations used by the bot.  
I’ve created a Postman collection that contains all the required GQL requests.  
If the bot stops working, you can replace the hashes using this collection.  
Once updated, simply export your collection and replace the old one.

> [!NOTE]  
> The updated collection must have the same name as the original one.

## Contributing

This app was built using [Visual Studio](https://visualstudio.microsoft.com) and [Rider](https://www.jetbrains.com/rider/).
We welcome contributions! To contribute, follow these steps:

1. Fork the repository.
2. Create a new branch: `git checkout -b feature/YourFeature`.
3. Commit your changes: `git commit -am 'Add some feature'`.
4. Push the branch: `git push origin feature/YourFeature`.
5. Open a pull request.

## License

This project is licensed under the MIT License. See the [LICENSE](LICENSE.txt) file for details.

> **Disclaimer**
> This project is provided for educational purposes and personal use only. Use it at your own risk. By using this project, you acknowledge that you have been warned. The author cannot be held responsible for any suspension, limitation, or banning of your accounts. Issues related to account limitations, suspensions, or bans will not be considered. Any use for automated farming or bot farms is strictly discouraged.