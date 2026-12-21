<div align="center">

<img src="icon.png" width="96" alt="ALL Cloud Gaming icon">

# ALL Cloud Gaming

**Every cloud gaming service, inside your Playnite library.**

See which of *your* games you can stream right now, and everything your subscriptions let you play, without opening ten websites.

[**⬇ Download the latest release**](https://github.com/MusaibUmar/CloudGaming_playnite/releases/latest) · Free · No account or key needed

<!-- SCREENSHOT: statistics page, full width (docs/stats.png) -->

</div>

---

## Why you'll like it

🎮 **Your games, streamable.** Your library is tagged with where each game streams *with the copy you already own*: GeForce Now, Boosteroid, Xbox Cloud Gaming, PlayStation Cloud and more.

☁ **One library for all your subscriptions.** Game Pass, PS Plus Premium, Luna, Blacknut, Antstream, Sora Stream and JioGames, merged into one **Cloud Games** library. Each game appears once, even when three services have it. Press Play to start it in your browser on your favourite service.

📊 **See it all at a glance.** A statistics page in the sidebar shows where your games stream, which library streams best, how your services overlap, and how much each plan really gives you.

⏳ **Don't miss a game.** *Leaving soon* and *Coming soon* tags for Xbox, PlayStation and Luna, so you play it before it's gone.

🌍 **Made for your country.** Pick where you live: services not sold there grey out, and catalogues follow your region.

🔒 **Light and safe.** No logins, no keys, no tracking. It reads public game lists once a day and only touches its own tags and links.

<!-- SCREENSHOT: library with Cloud Games entries and Play: tags (docs/library.png) -->

## Services

| | Service | What you get |
|---|---|---|
| 🟢 | **Xbox Cloud Gaming** | Your Game Pass plan's cloud games (Essential, Premium or Ultimate) **plus** Xbox copies you own |
| 🟢 | **PlayStation Plus Premium** | Every game Premium streams **plus** PlayStation copies you own |
| 🟢 | **Sora Stream** | Its catalogue, and on Pro, the Steam, Epic and Battle.net games you own |
| 🔵 | **Amazon Luna** | Luna Standard (with Prime) or Luna Premium |
| 🔵 | **Blacknut**, **Antstream Arcade**, **JioGames Cloud** | Their full catalogues |
| 🔴 | **GeForce Now** | The games you own on the stores it supports |
| 🔴 | **Boosteroid** | The games you own on the stores it supports |
| 🔴 | **Nintendo Cloud** | The games you own |

🔴 you need to own the game · 🟢 your own games **and** the plan's · 🔵 the plan's games only

The same colours run through the whole add-on, so you can always tell at a glance what a service needs. You can change them in settings.

## Get started in a minute

1. **Download** the `.pext` file from the [latest release](https://github.com/MusaibUmar/CloudGaming_playnite/releases/latest).
2. **Drag it onto Playnite** (or open it) and restart Playnite when asked.
3. **Pick your country and services** in the setup window that opens.

That's it. Your library is checked in the background, and the **Cloud Games** library fills in on its own.

<!-- SCREENSHOT: setup window (docs/setup.png) -->

## What you'll see in Playnite

- **Tags** such as `Play: GeForce Now`, `Play: Xbox Cloud Gaming`, `Play: Leaving soon`. Filter or group your library by them.
- **Play links** such as `▶ Play on GeForce Now` on the game page, and under *Where to play* in the right-click menu.
- **A platform per service** in the Cloud Games library, such as *Amazon Luna* or *Blacknut (Standard)*, so you can group by it.
- **Game details** for cloud games: cover, genres, description, developers and release date.
- **Cloud Games Statistics** (☁ in the sidebar): headline numbers, per-service and per-library charts, a block chart, pie charts, a library-to-service flow chart and a Venn diagram. Pick which charts you want and drag them into your own order.
- **Alerts** (optional, off by default): a notification when one of your games starts streaming somewhere.

<!-- SCREENSHOT: settings page (docs/settings.png) -->

## Good to know

<details>
<summary><b>Already use our Game Pass, PS Plus or Luna catalogue add-on?</b></summary>

Turn that service off in this add-on's settings, or those games show up twice. Games added by those add-ons never get tags or links from this one.
</details>

<details>
<summary><b>What happens to a game that leaves every service?</b></summary>

It's removed from the Cloud Games library, unless you've played it. Then it stays, tagged `Play: Not streaming any more`, so your playtime isn't lost.
</details>

<details>
<summary><b>How does it match my games to the services?</b></summary>

Steam games match by their Steam id. Everything else matches by title, ignoring case, accents, ™/®, bracketed bits and edition or platform suffixes ("Deluxe Edition", "PS4 & PS5"). "Remastered", sequels and numbers count, so *Dark Souls* never matches *Dark Souls Remastered*. Stream-your-own services only count copies from a store they accept.
</details>

<details>
<summary><b>Does it change anything else in my library?</b></summary>

No. It only adds and removes its own tags and links. *Remove this plugin's tags and links* in the main menu takes them all off again.
</details>

<details>
<summary><b>Where does the data come from?</b></summary>

| Data | Source |
|---|---|
| Xbox Cloud Gaming, PS Plus Premium | Our daily copy of the official catalogues, by country |
| Amazon Luna | Our daily copy of Luna's catalogue, by region |
| Blacknut, Antstream, JioGames, Nintendo Cloud, Xbox/PlayStation stream-your-own | [Cloud Dosage](https://clouddosage.com/games) |
| Sora Stream | Sora Stream's own game lists |
| GeForce Now, Boosteroid | NVIDIA's and Boosteroid's public game lists |
| Game details | [IGDB](https://www.igdb.com) |

Everything is refreshed daily and served from our own API, so the add-on needs no keys.
</details>

<details>
<summary><b>Is the download safe?</b></summary>

Every release lists the file's SHA-256 checksum. To check yours in PowerShell, run `(Get-FileHash .\<file>.pext -Algorithm SHA256).Hash`. It must match the one in the release notes. The full source is in this repository.
</details>

## Feedback

Found a game that's missing or matched wrong? Got an idea? [Open an issue](https://github.com/MusaibUmar/CloudGaming_playnite/issues). It helps a lot.

If the add-on is useful to you, a ⭐ on this repository helps other Playnite users find it.

## Credits

Cloud streaming data from [Cloud Dosage](https://clouddosage.com/games). Game details from [IGDB.com](https://www.igdb.com). GeForce Now and Boosteroid game lists from NVIDIA and Boosteroid. Not affiliated with any of the services listed.

---

<details>
<summary><b>For developers</b></summary>

```
powershell -ExecutionPolicy Bypass -File .\build.ps1                # dist\*.pext
powershell -ExecutionPolicy Bypass -File .\tests\run.ps1            # unit checks + a live run against the real data
powershell -ExecutionPolicy Bypass -File .\tests\render.ps1 <dir>   # statistics, settings and setup as PNGs, no Playnite needed
powershell -ExecutionPolicy Bypass -File .\tests\design.ps1 <dir>   # the design test cases, dark and light theme, with screenshots
```

**Releasing:** raise `Version` in `extension.yaml`, commit and push, then run `release.ps1`. It builds and tests, publishes the `.pext` with its `.sha256` and the checksum in the notes, and checks the uploaded file. The add-on looks for this repository's latest release once a day.

**Data terms:** Cloud Dosage agreed to us re-serving their data with a link back, and IGDB is free for non-commercial use with credit. Keep the credits on the settings page and above.
</details>
