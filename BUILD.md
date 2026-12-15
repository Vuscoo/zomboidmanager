# Building Zomboid Manager from source

For end users: download the ready-made EXE from [Releases](https://github.com/catgirl3d/zomboidmanager/releases) instead.

## Requirements

- Windows 11 (x64) recommended
- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- [Microsoft Edge WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/)

## Setup

1. Clone this repository.
2. Optional: copy `config.example.json` to `%LocalAppData%\ZomboidManager\config.json` and fill in paths / RCON / Discord placeholders.  
   You can also skip this and configure everything in the app **Settings** UI on first launch.
3. Build and run:

```powershell
dotnet build ZomboidManager.csproj
dotnet run --project ZomboidManager.csproj
```

Or open `ZomboidManager.csproj` in Visual Studio and press F5.

> Tip: keep RCON on `127.0.0.1` / your LAN. Do not expose it to the public internet.

## Building a Release EXE

Produces one self-contained `ZomboidManager.exe` (win-x64). The target PC does **not** need the .NET runtime installed. Code signing is a separate step afterward (SignPath, Azure Trusted Signing, etc.).

```powershell
dotnet publish ZomboidManager.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o "dist\ZomboidManager"
```

Or use the included publish profile:

```powershell
dotnet publish ZomboidManager.csproj -p:PublishProfile=Release-Win-x64
```

Output: `dist\ZomboidManager\ZomboidManager.exe` — that is the file you sign and upload to GitHub Releases.

## Running tests

```powershell
dotnet test
```

The solution contains the app and the xUnit project. For a single project:

```powershell
dotnet test ZomboidManager.Tests/ZomboidManager.Tests.csproj
```

### JavaScript tests

The WebView UI has Node-based unit and browser characterization tests. They require Node.js 22+ and use the installed Edge/Chrome through `playwright-core`; no browser download is needed.

```powershell
npm install
npm run test:js
```

## UI playground

A dev-only page for working on the Web UI without the C# host: the real `wwwroot/index.html` runs in Edge/Chrome with a fake WebView2 bridge, mocked host data, and a small panel for switching server scenarios.

```powershell
npm run ui:playground
```

Open the printed `http://127.0.0.1:5179/` URL. The panel highlights host actions the mock does not answer yet ("unmocked"), so extending mock data starts in `dev/playground/bridge.js` and `dev/playground/scenarios.js`. Nothing under `dev/` is embedded into the app EXE.

## Sensitive data

- Real `config.json` (paths, RCON password, Discord webhook) must **never** be committed.
- Use `config.example.json` as the public template (placeholders only).
- Runtime settings live under `%LocalAppData%\ZomboidManager\`.
