<img src="docs/logo.png" alt="Etrip Analyzer logo" width="96" align="right">

# Etrip Analyzer

⭐ If Etrip Analyzer earns a place on your machine, [star it on GitHub](https://github.com/kreaton/EtripAnalyzer) — it's free, made by one developer, and stars are how other people find it. I'd also be grateful if you <a href="https://www.buymeacoffee.com/phejndorf"><img src="https://img.shields.io/badge/buy%20me%20a%20coffee-FFDD00?style=flat&logo=buymeacoffee&logoColor=black" alt="buy me a coffee ☕" align="top"></a> to show your appreciation.

⬇️ **[Download the installer](https://github.com/kreaton/EtripAnalyzer/releases/latest/download/EtripAnalyzer-win-Setup.exe)** · [How to install](#install)

A Windows app (.NET 10, WPF) that reads the trip export from the MyPeugeot app – the Stellantis
`*.myp` format – stores the trips in a local SQLite database and shows what they add up to:
distance, energy and **km per kWh** per trip, per day, week, month and year.

Made for a Peugeot E-2008, but any Stellantis EV export in the same format should work.

![Etrip Analyzer: trip list with totals, efficiency and the selected trip's details](docs/screenshot.png)

<sub>The screenshot uses a demo copy of the database: the VIN, places and positions are replaced.</sub>

## Features

- **Import** a MyPeugeot export (`*.myp`, also `*.myp.json` or `*.json`) from any folder, or drop it onto
  the window. Re-importing a newer export updates the trips you already have instead of duplicating them.
- **Trip list** with departure and arrival times, from/to, distance, driving time, kWh, km/kWh,
  average speed and battery %; a **details pane** with addresses, odometer, coordinates, a route link
  to OpenStreetMap and the raw export data.
- **Filters**: period presets (today, yesterday, last 7 or 30 days, this or last month, this year) or your own dates, minimum distance, address search.
- **Summary cards** for the selection: trips, distance, energy, efficiency, driving time, average trip,
  estimated cost (enter your price per kWh) and the longest / best / worst trips.
- **Summary by period** (day, week, month, year) and a **chart** of km/kWh per month.
- **Data checks**, because the export is not always complete:
  - *Gaps* – odometer kilometres between one trip's end and the next trip's start, i.e. driving the car
    never logged as a trip.
  - *Estimates* – for trips where the car reported 0 Wh or nothing, energy is estimated from the drop in
    battery % since the previous trip, using the kWh per 100 % worked out from the trips that do report
    energy. Estimates are marked with `~` and kept apart from the reported figures.
  - *Errors* – trips with no or implausible energy figures, or no position, are marked and can be hidden.

## Getting the data out of MyPeugeot

1. In the MyPeugeot app, open the **Driving** tab (*Kørsel*) and tap the **download** icon at the top.
2. On the driving data screen (*Kørselsdata*), under **See your driving data on another smartphone**
   (*Se dine kørselsdata på en anden smartphone*), tap **Export** (*Eksporter*).
3. The app creates a `*.myp` file and offers to share it: e-mail it to yourself, save it on the PC and
   import it in Etrip Analyzer (or drop it onto the window).

Don't use **Export your driving data** (*Eksporter dine kørselsdata*) at the top of that screen: that is
the Excel/CSV export, which lacks data the app needs (see below).

<p>
  <img src="docs/IMG_9894.PNG" alt="MyPeugeot: the Driving tab, with the download icon at the top" width="280">
  &nbsp;
  <img src="docs/IMG_9895.PNG" alt="MyPeugeot: the driving data screen, with Export under 'See your driving data on another smartphone'" width="280">
</p>

<sub>Screenshots from the Danish version of the app.</sub>

## Notes on the export format

- Energy (`otherEnergyConsumption`) is in Wh per trip; battery level (`otherEnergyLevel`) is the % at the
  end of the trip.
- Timestamps are written with a `Z` but are the car's local wall-clock time, not UTC.
- The MyPeugeot CSV export holds the same trips but lacks battery %, start odometer, most coordinates and
  the trip ids, so it cannot replace the JSON.

## Install

**[Download the installer](https://github.com/kreaton/EtripAnalyzer/releases/latest/download/EtripAnalyzer-win-Setup.exe)** and run it. If your PC doesn't have the .NET 10 Desktop Runtime yet, the installer adds it.

The installer isn't code-signed and not many people have downloaded it yet, so expect warnings along the way.

The [illustrated install guide](https://kreaton.github.io/WindowsApps/#install) shows each step, and also covers [other blockers](https://kreaton.github.io/WindowsApps/#blocked) such as Smart App Control, antivirus and work PCs.

**You only need to install it once: the app updates itself.** It checks for a newer version each time it starts, downloads it in the background and installs it when you close the app.

It installs for your user only, so it needs no admin rights.

Every push to `main` builds and publishes a new release (`.github/workflows/release.yml`).

## Build and run

The date picker comes from [Kreaton.DatePickers](https://github.com/kreaton/DatePickers) on GitHub Packages, which wants a GitHub sign-in also for public packages. Do this once per PC, in PowerShell and with your own user name:

```powershell
gh auth refresh -h github.com -s read:packages
dotnet nuget add source https://nuget.pkg.github.com/kreaton/index.json --name kreaton --username USER --password (gh auth token)
```

Then:

```powershell
dotnet run --project src/EtripAnalyzer
```

The database is kept in `Documents\EtripAnalyzer\trips.db`.

## Licence

MIT – see [LICENSE](LICENSE). Credits are in [CREDITS.md](CREDITS.md) and third-party components in
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md); the app shows them under the ⓘ button.
