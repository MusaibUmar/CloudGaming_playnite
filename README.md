# Where to Play (Cloud Gaming) — Playnite add-on

![Cloud gaming statistics](docs/stats.png)

Two things in one add-on:

1. **A "Cloud Gaming" library** of the games your cloud subscriptions stream: one entry per game, even when several services have it. Play opens your top-ranked service in the browser, and the right-click menu has the others.
2. **Tags and links on the games you own** for the cloud services that stream *your copy*: GeForce Now, Boosteroid, Nintendo Cloud, and Xbox / PlayStation cloud for copies from their stores.

| Service | Kind | Where the data comes from |
|---|---|---|
| Xbox Cloud Gaming | library: cloud games of your Game Pass plan (Essential / Premium / Ultimate), leaving dates, coming games | our public API (`brainlesswarrior…/gamepass/<CC>.json`) |
| PlayStation Plus Premium | library: games that stream (Premium is the only plan that does), leaving dates, announced games | our public API (`…/psplus/<CC>.json`) |
| Amazon Luna | library: games of your plan, Luna Standard (with Prime) or Luna Premium | our Luna API (`luna-api…/games?region=<CC>`) |
| Blacknut, Antstream, Sora, JioGames | library | [Cloud Dosage](https://clouddosage.com/games), through our cloud gaming API (`cloudgaming…/index.json`) |
| GeForce Now | your copy: the stores each game streams from | NVIDIA's games list (the API nvidia.com/geforce-now/games uses) |
| Boosteroid | your copy: the stores each game streams from | Boosteroid's public games API (the one boosteroid.com/games uses) |
| Nintendo Cloud, Xbox / PlayStation stream-your-own | your copy | Cloud Dosage |
| Game details for the library | genres, themes, modes, description, cover, release date, developers, publishers | [IGDB](https://www.igdb.com), through our cloud gaming API (`cloudgaming…/igdb.json`) |

What it does in Playnite:
- **Tags**: library games get their services (`Play: Xbox Cloud Gaming`, `Play: Amazon Luna`, ...) plus `Play: Leaving soon` / `Play: Coming soon` for Xbox, PlayStation and Luna. Your own games get `Play: GeForce Now`, `Play: Boosteroid`, ...
- **Links** `▶ Play on GeForce Now` … on the game page and in the right-click menu → *Where to play*.
- **Alerts** (Playnite notifications, off by default): one of your games starts streaming with your copy somewhere.
- **Cloud gaming statistics** (sidebar, ☁): how many of the games you own each cloud service streams *with your copy* (top 3 first), and per library; tick libraries to see their numbers alone. Xbox / PlayStation / Nintendo Cloud count only copies from that console's store; GeForce Now and Boosteroid use their own games lists for which stores each game supports.
- **Genre filter** (settings → Advanced): leave out cloud games with genres or themes you don't want, e.g. `RPG, Horror`, for all services at once.
- A game that leaves every service is removed from the library, unless you've played it: then it stays, tagged `Play: Not streaming any more`.
- If you use our Game Pass, PS Plus or Luna catalogue plugin, turn that service off here, or the games show twice. Games those plugins add are skipped for tags by default.

## Matching
Steam games match Cloud Dosage by Steam app id (exact). Everything else matches by normalised title: case, accents, ™/®, bracketed bits and edition/platform suffixes ("Deluxe Edition", "PS4 & PS5", "(Windows Version)") are ignored; "Remastered", sequels and numbers are not. See `src/Matcher.cs`.

Cloud Dosage lists some services without a link; those are often out of date (Dec 2026 check: 43 of 107 Luna entries stale), so they're hidden unless you tick *Also count services … without a play link*. Its Luna list is ignored when our own Luna data is on.

## Build and test
```
powershell -ExecutionPolicy Bypass -File .\build.ps1        # dist\*.pext
powershell -ExecutionPolicy Bypass -File .\tests\run.ps1    # 20+ unit checks + a live run against the real data
powershell -ExecutionPolicy Bypass -File .\tests\render.ps1 <dir> # statistics screen + settings page as PNGs, real data, no Playnite needed
```
Install by dragging `dist\*.pext` onto Playnite.

## Before publishing
1. Cloud Dosage data: our daily copy is live and Cloud Dosage agreed to us re-serving it (Dec 2026), as long as we link back. The settings page and the Credits section below link to clouddosage.com. Keep both.
2. IGDB: free use is for non-commercial projects, and the add-on credits IGDB.com on the settings page and below. Keep both.
3. Releases: the add-on checks this repo's latest GitHub release once a day and tells the user when a newer version exists. To release, raise `Version` in `extension.yaml`, commit and push, then run `powershell -ExecutionPolicy Bypass -File .\release.ps1`. It builds and tests, publishes the `.pext` with its `.sha256` and the checksum in the notes, and checks the uploaded file.

   **Checking a download:** `(Get-FileHash .\<file>.pext -Algorithm SHA256).Hash` must match the SHA-256 in the release notes.

## Credits

Cloud streaming data from [Cloud Dosage](https://clouddosage.com/games). Game details from [IGDB.com](https://www.igdb.com). GeForce Now and Boosteroid game lists from NVIDIA and Boosteroid.
