# Errant Venture 11

The multiplayer lobby for X-Wing vs. TIE Fighter, Balance of Power and X-Wing Alliance, moved from Visual Basic 6 to VB.NET on .NET 10. It runs on 64-bit Windows 10 and 11. Version 11 clients and servers cannot talk to version 10.

## Download

- **Players:** [ErrantVenture.exe](https://github.com/ironsniper1/Errant-Venture-Source-VBNET/releases/latest/download/ErrantVenture.exe)
- **Server owners:** [ErrantVentureServer.exe](https://github.com/ironsniper1/Errant-Venture-Source-VBNET/releases/latest/download/ErrantVentureServer.exe)

Each is a single file that runs as it is, with nothing else to install. You still need your own copy of the games. The programs are not code-signed, so Windows may show "Windows protected your PC" the first time. Checksums are in `Downloads\SHA256SUMS.txt`.

## What's here

| Folder | What it is | Replaces |
|---|---|---|
| `Client` | The player's program | `sample.vbp` |
| `Server` | The lobby server | `sampleecho.vbp` |
| `Core` | Network protocol, encryption, accounts, game rooms | socket code in the forms |
| `Tests` | Automated tests | |
| `Downloads` | The programs, ready to run | |

## Build and run

Run these in this folder:

```powershell
dotnet run --project Server
dotnet run --project Client
dotnet run --project Tests
```

To make copies for people who do not have .NET installed (larger files, nothing else to install):

```powershell
dotnet publish Client -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o publish\client
dotnet publish Server -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o publish\server
```

## Setting up a server

1. Start the server. Allow it through Windows Firewall if asked, and forward TCP port 2020 in your router.
2. To bring over old players, open **Accounts**, press **Import from old server...** and choose the folder with `pwdfile.dat`. Old passwords keep working.
3. Select your own account and press **Make SuperAdmin**.
4. Give players your address and the fingerprint from the server window. They are asked to confirm it the first time they connect.

The server keeps its data in `%LOCALAPPDATA%\ErrantVenture\Server`. Back up that folder. If `server.pfx` is lost, every player gets a warning that the server has changed.

## Hosting games

- Forward the game room port (TCP 2304 unless changed in Settings) to your computer, as well as the ports the game itself uses: 2300-2400 and 47624, TCP and UDP.
- The client finds games through the registry. If yours is not found, choose its program in Settings.
- These games use DirectPlay. On Windows 10 and 11, turn it on under **Windows Features > Legacy Components > DirectPlay**.

## Files that moved

| Version 10 | Version 11 |
|---|---|
| `pwdfile.dat`, `admin.dat` | `accounts.json` (passwords are hashed) |
| `banned.dat` | `bans.json` |
| `filter.dat` | `filter.txt` |
| `remport.dat` | port box in the server window |
| `hosts.dat`, `port.dat`, `xvtpwdlog.dat` | `%APPDATA%\ErrantVenture\client.json` |
| `OR.dat` | "Public address" in the client's Settings |
