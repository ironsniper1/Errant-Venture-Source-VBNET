# Errant Venture

> **Errant Venture was created by TRA_Stresser for the X-Wing vs. TIE Fighter (XvT) and X-Wing Alliance (XWA) community after the MSN Gaming Zone closed. It has now been updated for modern Windows.**

Errant Venture is a multiplayer lobby for the classic X-Wing games. Meet other pilots, chat, open a game room, and launch everyone into the same match with one button.

![The lobby, seen by a SuperAdmin](Screenshots/lobby.png)

**Contents:** [Download](#download) · [Features](#features) · [Player guide](#player-guide) · [Hosting a game](#hosting-a-game) · [Running a server](#running-a-server) · [Troubleshooting](#troubleshooting) · [Security and privacy](#security-and-privacy) · [Coming from version 10](#coming-from-version-10) · [For developers](#for-developers)

## Download

| | |
|---|---|
| **Players** | [ErrantVenture.exe](https://github.com/ironsniper1/Errant-Venture-Source-VBNET/releases/latest/download/ErrantVenture.exe) |
| **Server owners** | [ErrantVentureServer.exe](https://github.com/ironsniper1/Errant-Venture-Source-VBNET/releases/latest/download/ErrantVentureServer.exe) |

Each program is a single file. There is no installer, and you do not need .NET or anything else.

**You need:**

- 64-bit Windows 10 or 11
- Your own installed copy of a supported game
- The address of an Errant Venture server, or a server of your own

The programs are not code-signed, so Windows may show "Windows protected your PC" the first time. If you downloaded the file from this page, choose **More info**, then **Run anyway**.

### Supported games

| Short name | Game |
|---|---|
| XVT | X-Wing vs. TIE Fighter |
| BOP | X-Wing vs. TIE Fighter: Balance of Power |
| XWA | X-Wing Alliance |

## Features

- Lobby chat, plus private messages called *pages*
- Game rooms for 2 to 8 players, with an optional password
- One-button launch: when the host launches, the game starts for everyone in the room
- Finds installed games automatically
- Player status and connection delay in the player list
- Automatic reconnect if the server drops out, and hosted rooms are listed again afterwards
- Language filter that each player can turn off
- Moderator tools: punt, ban, unban and change rank
- Encrypted connections and hashed passwords
- The original pictures and sounds

## Player guide

### Logging in

![The login page](Screenshots/login.png)

1. Start `ErrantVenture.exe` and accept the terms of service.
2. Enter the server's address in **Host**. Leave **Port** at 2020 unless the server's owner tells you otherwise.
3. Press **Register...** the first time. User IDs are 3 to 24 characters, and it is customary to put your club first, as in `TRA_Stresser`. Passwords need at least 8 characters.
4. The first time you connect, you are shown the server's *fingerprint*. Compare it with the one the owner gave you, and choose **Yes** if they match.

After that, enter your user ID and password and press **Login**. The client remembers the servers you have used.

### The lobby

The letter in front of each player shows what they are doing:

| Letter | Meaning |
|---|---|
| L | Lurking in the lobby |
| A | Away |
| H | Hosting a room |
| G | Guest in a room |
| P | Playing |

- **Send a page:** double-click a player, or select them and press **Page**. Players who are in a game can't be paged.
- **See who is in a room:** hold the mouse over it in the **Game Rooms** list.
- **Turn off sounds:** tick **Mute Sounds?**
- **Turn off the language filter:** tick **Disable Language Filter?** While it is on, filtered words show up as "Smurf".

### Joining a game

1. Select a room and press **Join Game**, or double-click the room. Enter the password if it asks for one.
2. Chat with the others until everyone is ready.
3. When the host launches, your game starts by itself. You can also press **Launch** yourself.
4. When you leave the game, press **Back** to return to the room.

## Hosting a game

![A game room, seen by its host](Screenshots/room.png)

1. Press **Host Game**, then choose the number of players, a name, a password if you want one, and the game.
2. Wait for players to join. You can change the game or the password, and remove players.
3. Press **Launch**. The game starts for you and everyone in the room.
4. Press **Back** when you are done playing.

### Ports to open

Rooms run on the host's own computer, so other players must be able to reach it. Allow Errant Venture and the game through Windows Firewall if asked. If you are behind a router, forward these ports to your computer:

| Port | Protocol | Used by |
|---|---|---|
| 2304 | TCP | The game room (can be changed in **Settings**) |
| 2300-2400 | TCP and UDP | The game (DirectPlay) |
| 47624 | TCP and UDP | The game (DirectPlay) |
| 6073 | TCP and UDP | The game (DirectPlay) |

Players who only join rooms do not need to open any ports for Errant Venture itself.

### Client settings

- **Game locations:** if a game is not found, press **Browse...** and choose its program.
- **Game room port:** the TCP port for rooms you host.
- **Public address:** normally left empty. Fill in your internet address or host name if players can't reach your rooms, for example when you host from the same home network as the server.

## Running a server

1. Start `ErrantVentureServer.exe`. It begins listening on port 2020 at once.
2. Allow it through Windows Firewall, and forward **TCP port 2020** to that computer.
3. Register your own account with the client.
4. In the server window, open **Accounts**, select your account and press **Make SuperAdmin**.
5. Give your players the server's address and its fingerprint. The **Copy** button next to the fingerprint copies it.

### Ranks

| Rank | Can do |
|---|---|
| User | Chat, page, host and join |
| Moderator | Also punt, ban and unban players |
| Admin | Also change ranks below their own |
| SuperAdmin | Everything, including giving the Admin and SuperAdmin ranks |

Moderators and Admins can only act on players who rank below them. A ban covers the account and, if the player is online at the time, the copy of Errant Venture they are using.

### The server window

- **Lobby:** who is online and which rooms are open. **Remove from lobby** disconnects a player.
- **Accounts:** change ranks, reset a forgotten password, or import from an old server. Players can't change their own password in the client yet, so resets are done here.
- **Language filter:** edit the word list, one word per line, then press **Reload filter file**.
- **Port:** choose another port and press **Change port**. Everyone online is disconnected.

### Server files

Everything is kept in `%LOCALAPPDATA%\ErrantVenture\Server`:

| File | Contents |
|---|---|
| `accounts.json` | Accounts, ranks and password hashes |
| `bans.json` | Bans |
| `filter.txt` | Language filter words |
| `settings.json` | The port |
| `server.pfx` | The server's identity |
| `logs` | One log per day, including lobby chat |

Back up this folder and keep it private. If `server.pfx` is lost, the fingerprint changes and every player is warned that the server is not the same one as before.

## Troubleshooting

**The game doesn't start, or can't connect.** These games use DirectPlay, which modern Windows leaves turned off. Open **Turn Windows features on or off**, expand **Legacy Components**, tick **DirectPlay**, and restart if asked.

**"None of the supported games was found."** Open **Settings** and use **Browse...** to choose the game's program.

**"The host can't be reached."** The host's port 2304 is blocked by a firewall or router. See [Ports to open](#ports-to-open). You can still page the host, and press **Launch** when they start.

**"Port 2304 could not be opened."** Another program is using it. Choose another game room port in **Settings**.

**The server can't be reached.** Check the address and port. The owner should check that the server window says "Running on port 2020" and that the port is forwarded.

**"The server has changed."** Its fingerprint is different from last time. Ask the owner whether they set the server up again before you continue.

**I forgot my password.** Ask the server's owner to reset it.

## Security and privacy

- Connections to the server and between players in a room are encrypted with TLS.
- The server stores only salted password hashes (PBKDF2). If you tick **Remember my password**, Windows encrypts it for your user account.
- The server decides who is a moderator. A modified client can't give itself a rank.
- Your internet address is not shown in the lobby. The server sees it, and so do the people in your game room and match, because games connect directly.
- Lobby chat is written to the server's log. Pages and room chat are not. Pages do pass through the server.

The games' own network traffic is outside Errant Venture's control and is not encrypted by it.

## Coming from version 10

Version 11 can't talk to version 10, so the server and all players need to update together.

To move an old server, open **Accounts**, press **Import from old server...** and choose the folder with `pwdfile.dat`. Accounts, staff ranks, bans and filter words are copied, and old passwords keep working.

> **Important:** version 10 kept passwords as readable text in `pwdfile.dat`, `xvtpwdlog.dat` and the `EVerrorlog` files. Delete those files once the import has worked, and never share them.

| Version 10 | Version 11 |
|---|---|
| `pwdfile.dat`, `admin.dat` | `accounts.json` |
| `banned.dat` | `bans.json` |
| `filter.dat` | `filter.txt` |
| `remport.dat` | **Port** in the server window |
| `hosts.dat`, `port.dat`, `xvtpwdlog.dat` | `%APPDATA%\ErrantVenture\client.json` |
| `OR.dat` | **Public address** in the client's settings |

**Other differences**

- Rooms use one TCP port instead of several.
- Bans no longer rely on the MAC address.
- The delay shown is to the server, not between players.
- Text-to-speech is not included.

## For developers

Errant Venture was written in Visual Basic 6. Version 11 is a rewrite in VB.NET on .NET 10, using Windows Forms and no third-party packages.

| Folder | Contents |
|---|---|
| `Client` | The player's program |
| `Server` | The server window |
| `Core` | Protocol, encryption, accounts, lobby and game rooms |
| `Tests` | End-to-end tests |
| `Downloads` | Ready-to-run programs and their SHA-256 checksums |
| `Screenshots` | Pictures used on this page |

Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0), then run any of these in the repository's folder:

```powershell
dotnet run --project Server
dotnet run --project Client
dotnet run --project Tests
```

Both programs accept `--data <folder>` to keep their data somewhere else, which lets you run several clients on one computer. The server also accepts `--port <number>`.

To build the standalone programs:

```powershell
dotnet publish Client -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o publish\client
dotnet publish Server -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o publish\server
```

The original 2019 conversion to VB.NET is still in this repository's history, under "First commit".

## Credits

- **TRA_Stresser**, who created Errant Venture
- The XvT and XWA community, who kept flying

Errant Venture is a fan project. It is not affiliated with or endorsed by Lucasfilm, Disney or Microsoft, and it does not include any of the games.
