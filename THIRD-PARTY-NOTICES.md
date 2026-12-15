# Third-party notices

**Etrip Analyzer** is © 2026 Per Hejndorf and is licensed under the [MIT License](LICENSE), except where stated below. This file lists the third-party components it uses, each under its own licence. Licence texts and copyright notices are kept by the upstream projects at the *Source* links; where a licence requires its notice to travel with binaries, the upstream package already carries it.

_Last reviewed: 2026-12-15. Versions are the ones resolved in this repository at that date; Dependabot keeps them current, so check the project file for the exact version of a given release._

## Libraries included in the application

| Library | Version | Licence | Source | Modified |
|---|---|---|---|---|
| Microsoft.Data.Sqlite | 10.0.16 | MIT | [NuGet](https://www.nuget.org/packages/Microsoft.Data.Sqlite/10.0.16) · [source](https://github.com/dotnet/efcore) | No |
| Velopack | 1.3.39-g8d2844f | MIT | [NuGet](https://www.nuget.org/packages/Velopack/1.3.39-g8d2844f) · [source](https://github.com/velopack/velopack) | No |

<details>
<summary>Indirect (transitive) dependencies — 5 packages</summary>

These packages are pulled in by the libraries above and are shipped with the application. All are used unmodified.

| Library | Version | Licence | Source | Modified |
|---|---|---|---|---|
| Microsoft.Data.Sqlite.Core | 10.0.16 | MIT | [NuGet](https://www.nuget.org/packages/Microsoft.Data.Sqlite.Core/10.0.16) | No |
| SQLitePCLRaw.bundle_e_sqlite3 | 2.1.14 | Apache-2.0 | [NuGet](https://www.nuget.org/packages/SQLitePCLRaw.bundle_e_sqlite3/2.1.14) · [source](https://github.com/ericsink/SQLitePCL.raw) | No |
| SQLitePCLRaw.core | 2.1.14 | Apache-2.0 | [NuGet](https://www.nuget.org/packages/SQLitePCLRaw.core/2.1.14) · [source](https://github.com/ericsink/SQLitePCL.raw) | No |
| SQLitePCLRaw.lib.e_sqlite3 (includes the SQLite library, public domain) | 2.1.14 | Apache-2.0 | [NuGet](https://www.nuget.org/packages/SQLitePCLRaw.lib.e_sqlite3/2.1.14) · [SQLite](https://sqlite.org/copyright.html) | No |
| SQLitePCLRaw.provider.e_sqlite3 | 2.1.14 | Apache-2.0 | [NuGet](https://www.nuget.org/packages/SQLitePCLRaw.provider.e_sqlite3/2.1.14) | No |

</details>

## Build and tooling (not distributed)

| Component | Version | Licence | Source | Modified |
|---|---|---|---|---|
| .NET Desktop Runtime (prerequisite, installed separately by Setup if missing; not bundled) | 10.0 | MIT | [dotnet/runtime](https://github.com/dotnet/runtime) | No |
| vpk (Velopack packaging tool) | 1.3.39-g8d2844f | MIT | [source](https://github.com/velopack/velopack) | No |

## Online services and data

| Service | Used for | Terms |
|---|---|---|
| OpenStreetMap | "Show route on OpenStreetMap" opens a route in your browser; no data is sent by the app itself | © OpenStreetMap contributors, [ODbL](https://opendatacommons.org/licenses/odbl/) |
| GitHub Releases | Update checks and downloads | [GitHub Terms of Service](https://docs.github.com/site-policy/github-terms/github-terms-of-service) |

Your trip data stays on your PC: the app reads the export file you choose and keeps it in a local SQLite database.
