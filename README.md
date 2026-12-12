# Remove Series for Jellyfin

`Remove Series` adds non-destructive actions to Jellyfin's **Continue Watching** and **Next Up** rows. A user can hide one episode or the current entries of a series without changing watched flags or playback positions.

This is a fork of [Marshmello0w/jellyfin-plugin-remove-series](https://github.com/Marshmello0w/jellyfin-plugin-remove-series) that targets Jellyfin 12.4, keeps the Next Up row full, leaves a series' own page alone, can load its web menu through JavaScript Injector, and adds French.

## Features

- **Remove episode from Continue Watching** hides only the selected episode.
- **Remove series from Continue Watching** hides the episodes that were already present at that moment. Episodes played afterward can appear normally without restoring the older entries.
- **Remove series from Next Up** remains series-wide.
- Works from right-click, the three-dot action menu, and touch/long-press in Jellyfin Web.
- Hides every episode of that series from the selected row.
- Stores exclusions per user on the Jellyfin server, so the result also applies to native clients.
- Next Up stays full: the plugin asks Jellyfin for as many extra entries as the user has hidden series, then returns the page the client asked for, so rows are not left short and paging stays consistent.
- A series hidden from Next Up still shows its next episode on its own page and to "play next", because requests for a single series are not filtered.
- Shows a confirmation and an eight-second Undo action.
- Starting an individually hidden episode makes only that episode eligible again. Starting an episode also re-enables the series in Next Up.
- English, French and German web-interface text, following the user's Jellyfin display language.

## Requirements

- Jellyfin Server 12.4.x
- One of these, for the Jellyfin Web menu:
  - [File Transformation](https://github.com/IAmParadox27/jellyfin-plugin-file-transformation), which is used when present, or
  - [JavaScript Injector](https://github.com/n00bcodr/Jellyfin-JavaScript-Injector).

The menu integration modifies Jellyfin Web only. Once an exclusion has been created, the server-side filtering also affects other Jellyfin clients for that user. Without either plugin, the filtering still works and a warning is logged at startup.

## Installation through the plugin catalog

1. Open **Dashboard → Plugins → Repositories**.
2. Add the repository of File Transformation or JavaScript Injector, and install it.
3. Add the Remove Series repository:

   ```text
   https://raw.githubusercontent.com/matt1432/jellyfin-plugin-remove-series/refs/heads/main/manifest.json
   ```

4. Install **Remove Series**.
5. Restart Jellyfin and hard-refresh Jellyfin Web once.

## Usage

Open the action menu of an episode card in **Continue Watching** or **Next Up**, choose the episode or series action, and confirm. Only the selected home row is changed. Playback progress and watched state remain exactly as they were.

If removal was accidental, select **Undo** in the confirmation toast. Playing an individually hidden episode makes that episode eligible again; other previously hidden episodes stay hidden. Playing an episode also makes the series eligible for **Next Up** again.

## Privacy and data

The plugin stores only Jellyfin user IDs, series IDs, episode IDs, and exclusion timestamps in its own data directory. It never writes to Jellyfin user data, playback positions, watched flags, media metadata, or media files.

## Development

```powershell
dotnet build Jellyfin.Plugin.RemoveSeries.slnx --configuration Release
dotnet test Jellyfin.Plugin.RemoveSeries.slnx --configuration Release
npm test
```

The release workflow packages the plugin DLL, publishes a GitHub Release, computes the MD5 expected by Jellyfin, and prepends the release to `manifest.json`.

## License

GPL-3.0-only. See [LICENSE](LICENSE).
