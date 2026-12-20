![Twitch Drops Bot 1.4.1](docs/social-preview.png)

# Twitch Drops Bot

[![Release](https://img.shields.io/github/v/release/ImEnrok/TwitchDropsBot?label=release)](https://github.com/ImEnrok/TwitchDropsBot/releases/latest)
[![Tests](https://img.shields.io/github/actions/workflow/status/ImEnrok/TwitchDropsBot/ci.yml?branch=master&label=tests)](https://github.com/ImEnrok/TwitchDropsBot/actions)
[![License](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE.txt)
[![Updated](https://img.shields.io/badge/updated-December%202026-9146FF.svg)](#why-this-build-still-works)

**Automatic Twitch Drops farming for Windows, Linux and Docker.** Working in 2026, no browser required, pure GraphQL over HTTPS.

[Download for Windows](https://github.com/ImEnrok/TwitchDropsBot/releases/latest) · [Docker image](https://github.com/ImEnrok/TwitchDropsBot/pkgs/container/twitchdropsbot) · [Releases](https://github.com/ImEnrok/TwitchDropsBot/releases) · [FAQ](#faq)

![Twitch Drops Bot live console](docs/screenshots/live_en.png)

## What is new in 1.4.1

- **Device flow login fixed**: Twitch returns the pending response as `{"status":400,"message":"authorization_pending"}`. The parser now reads both the `error` and `message` fields, so the first login poll is no longer treated as an unexpected OAuth error and login completes normally.
- **Core tests**: 923 automated tests, including device flow response parsing.

## What is new in 1.4.0

- **Pulse live console UI**: a rebuilt WinForms interface with six sections (Live, Inventory, Rewards, Journal, Accounts, Settings), a dark and light theme, larger readable fonts and real drop and game artwork.
- **Live account cards**: one card per account with status, current campaign, reward, channel, progress bar and pause/resume controls.
- **Inventory page**: tree with In progress / Earned sections, game and reward images, details panel, search and filters, Expand all / Collapse all and a Refresh button.
- **Favourites and accounts**: favourite games are managed right from Live and Accounts, with add, remove and priority ordering. Accounts can be added, re-authenticated and removed from the app.
- **Built-in settings**: General, Notifications, Schedule, Avoided games, Backups and Updates open inside the modern window, no old settings form needed.
- **Smart campaign selection**: favourite game priority is preserved, campaigns that cannot be finished before their deadline are skipped, at-risk campaigns are promoted ahead of campaigns with spare time, and failed seed/start attempts are remembered between restarts.
- **Auto-seeding and discovery**: the bot finds live streams with drops enabled for favourite games, seeds new campaigns by watching briefly and skips subscription-only or already completed campaigns.
- **Account avatars**: Twitch profile pictures are shown on Live, Accounts and Inventory account chips.
- **About page**: author, version, release date, update check and the official stream-watching seal.
- **Safer updater**: update downloads validate every redirect target, verify SHA-256 when the release provides `SHA256SUMS.txt`, and clean up the temporary update folder after applying.

## Why this build still works

Twitch changes its backend regularly, and older drop bots stop counting watch time or fail to find campaigns. This project is maintained for 2026 and includes the fixes that matter in practice:

- **Watch time counts again**: stream segments are requested while watching, so Twitch advances the `X/60 minutes watched` counter.
- **No browser and no Kasada workaround**: the bot uses Twitch GraphQL directly over HTTPS with app tokens. Browser tokens and cookies are not used.
- **Game slug and channel checks fixed**: `game.slug` is resolved after campaign details, and channel participation is checked through `DropChannelCampaignsProgress`, so the bot does not watch a streamer who does not offer the campaign.
- **Inventory fallback**: accounts whose dashboard returns an empty campaign list still get campaigns from `Inventory.DropCampaignsInProgress`.
- **Auto-seeding for new accounts**: an account with a SMARTBOX token and an empty dashboard can still discover and start campaigns for favourite games.
- **Subscription-only rewards skipped**: drops that require a subscription or gift sub are filtered out and never waste watch time.
- **Persistent cooldowns**: failed seed and campaign start attempts are saved in `bot-cooldowns.json`, so a restart does not repeat the same dead campaign every time.
- **Clear logs**: debug lines are hidden in the journal by default, while log files keep full details.

## Screenshots

### Live console

![Live console, English](docs/screenshots/live_en.png)

### About page

![About page, English](docs/screenshots/about_en.png)

<details>
<summary>Russian interface preview</summary>

![Live console, Russian](docs/screenshots/live.png)

![About page, Russian](docs/screenshots/about.png)

</details>

## Features

- Support for Twitch and Kick campaigns (Rust) and Twitch Reward Campaigns (Minecraft items).
- Multiple Twitch and Kick accounts in one app.
- Favourite games priority list with add, remove and reorder controls.
- Deadline-aware scheduling: campaigns that would expire while waiting behind other favourites are moved forward; campaigns that cannot be finished in time are skipped with the `Not enough time` note.
- Discord webhook, Telegram bot and generic webhook notifications with persistent dedupe and condensed mode.
- Daily schedule, pause for 10 minutes / 1 hour / 8 hours, tray center, close to tray and optional hotkeys.
- Inventory tree, reward history with codes and CSV export, profile export/import and full backup/restore.
- In-app update check with SHA-256 verification and automatic installer.
- Headless Console build with `--add-account`, `--list-accounts`, `--doctor`, `--status-json` and `--minimized`.
- Docker image published to GHCR with Linux and Windows desktop builds in every release.

## Getting started

### Windows (recommended)

1. Open [Releases](https://github.com/ImEnrok/TwitchDropsBot/releases/latest) and download `TwitchDropsBot-WinForms-win-x64-1.4.1.zip`.
2. Extract the archive and run `TwitchDropsBot.WinForms.exe`.
3. Click **Add account**, open `https://www.twitch.tv/activate` and enter the device code. Keep the window open until the account is added.
4. Add your favourite games in **Live > Favourite games > Edit** or **Accounts > Favourite games > Edit**.
5. Press **Check campaigns** or wait for the automatic refresh. The bot starts watching a live channel with an eligible campaign.

`config.json` stores account tokens locally, so keep it private and make a copy before editing. The app keeps `config.json.bak` backups automatically. The archive also includes `Add-TwitchAccount.cmd`, a standalone helper for the same device-flow login.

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

### Compiled version

Whenever a new version is ready, it is published on the [Releases](https://github.com/ImEnrok/TwitchDropsBot/releases) page.

Every release includes a `SHA256SUMS.txt` file with SHA-256 checksums for all archives. Builds triggered manually from a development branch are published as prereleases and are not offered as stable updates.

Release tags must be numeric versions with 2 to 4 numeric parts, optionally prefixed with `v`, `c` or `release-` (for example `1.4.0`, `v1.4.0`, `c1.4.0` or `release-1.4.0`) and may include a prerelease suffix such as `1.4.0-beta.1` or `v1.4.0-rc.1`. The release workflow derives the build version from the tag, so the version shown by the app matches the tag used by the update checker. Tags with a prerelease suffix are published as GitHub prereleases, and the update checker ignores prerelease tags even if a release was not flagged as prerelease. Unsupported tag formats fail the workflow before the build.

### In-app updates (Windows)

The WinForms app can check for updates in **Settings > Updates** and on the **About** page. After the startup check is enabled (`CheckForUpdatesOnStartup` in `config.json`), the app shows a tray notification when a newer stable release is available.

- **Check for updates** asks the GitHub Releases API for the latest stable release and compares its version with the installed app version.
- **Download and install** downloads the WinForms x64 zip into `%TEMP%\TwitchDropsBot\update-<tag>`, verifies its SHA-256 checksum against `SHA256SUMS.txt` when the release provides one, checks the archive for unsafe paths and extracts it to a staging folder.
- After confirmation, the app closes and a hidden helper script waits for it to exit, copies the new files with `robocopy` while excluding `config.json*`, `*.bak` and `logs`, and restarts the app. Update steps are written to `update.log` in the temporary update folder. The temporary folder is removed after a successful restart.
- Update redirects are validated so the download cannot be redirected to an untrusted host.
- If no checksum file is published, the app shows a Yes/No warning (default **No**) before installing; choosing **No** cancels the update and removes the downloaded temporary files. The **Open release page** button opens the GitHub release page for manual download.

### Installing msquic

Msquic is needed to run the app since Kick needs HTTP version 3.0 to work.

Installation example for Debian 12:

```bash
sudo apt update && sudo apt install -y curl gnupg apt-transport-https ca-certificates && \
curl -sSL https://packages.microsoft.com/config/debian/12/packages-microsoft-prod.deb -o packages-microsoft-prod.deb && \
sudo dpkg -i packages-microsoft-prod.deb && rm packages-microsoft-prod.deb && \
sudo apt update && sudo apt install -y libmsquic
```

See [here](https://learn.microsoft.com/en-us/linux/packages) for more Linux packages.

## Usage

1. Download the bot.
2. Launch the bot.
3. Log in.
4. Close the bot.
5. Update the config file.
6. Relaunch the bot.
7. You are done.

### Updates

1. Download the new release.
2. Copy and paste your config file.
3. You are done.

## Hotkeys (desktop UI)

Hotkeys are disabled by default. Open **Settings**, go to **Hotkeys**, and press **Activate hotkeys**. The same section lists every shortcut. Hotkeys work while the bot window is active:

- `F5` - refresh the active account inventory
- `Ctrl+F` - focus inventory search
- `Ctrl+1` ... `Ctrl+9` - switch to account tab 1-9
- `Esc` - minimize the window to tray

## Console version

- Fully functional headless mode.
- Add an account with `--add-account --platform twitch` or `--add-account --platform kick`.
- `--status-json`, `--doctor` and `--list-accounts` help with monitoring and automation.

## FAQ

### Why does the bot skip some campaigns with "sub-only" or "no time based drops"?

Twitch marks rewards that require a channel subscription or gift sub. The bot sees the campaign, removes those rewards and skips the campaign when nothing watchable remains. This is intentional and saves watch time.

### Why are some campaigns not farmed even though they are visible in the Twitch inventory?

The Inventory section shows all campaigns Twitch returns for the account, including campaigns from older sessions and non-favourite games. The bot watches campaigns from favourite games, prioritized by your list and by deadline. Add the game to Favourite games to farm it.

### What if a game keeps failing to seed?

A failed seed attempt is remembered for 60 minutes in `bot-cooldowns.json` and is not repeated on every restart. If the campaign appears in the account inventory or dashboard during that time, the bot sees it immediately and farms it without waiting for the cooldown.

### Where are logs and config stored?

Near `TwitchDropsBot.WinForms.exe` by default: `config.json`, `bot-cooldowns.json`, `logs\logs-TwitchUser-<login>.log`. In Docker see the volume section above.

### Can I use browser cookies or web tokens?

No. Browser tokens hit a Kasada integrity check outside the browser, so they are useless for this bot. The app uses Twitch device-flow app tokens and GraphQL over HTTPS.

### Windows SmartScreen shows a warning when I run the app. Is that normal?

The build is not signed with a paid Windows code-signing certificate, so SmartScreen may warn about a new executable. Compare the SHA-256 checksum with `SHA256SUMS.txt` from the release or build from source.

## Postman

Twitch frequently changes the hashes for GQL operations used by the bot. The repository contains a Postman collection with all required GQL requests. If the bot stops working, update the hashes using this collection, export it, and replace the old collection.

> [!NOTE]
> The updated collection must have the same name as the original one.

## Contributing

This app is built with [Visual Studio](https://visualstudio.microsoft.com) and [Rider](https://www.jetbrains.com/rider/). Contributions are welcome:

1. Fork the repository.
2. Create a branch: `git checkout -b feature/YourFeature`.
3. Commit your changes: `git commit -am 'Add some feature'`.
4. Push the branch: `git push origin feature/YourFeature`.
5. Open a pull request.

## License

This project is licensed under the MIT License. See [LICENSE.txt](LICENSE.txt) for details.

> **Disclaimer**
> This project is provided for educational purposes and personal use only. Use it at your own risk. By using this project, you acknowledge that you have been warned. The author cannot be held responsible for any suspension, limitation, or banning of your accounts. Issues related to account limitations, suspensions, or bans will not be considered. Any use for automated farming or bot farms is strictly discouraged.
