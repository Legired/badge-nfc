# Badge NFC

*[Français](README.fr.md)*

Prepares NFC badges for the arcade cabinets that read **Aime** cards (SEGA): a blank MIFARE Classic badge
becomes an Aime card with its own access code, registered on an Aimedb server (ARTEMiS, ArcServer…).
The player then keeps their game profiles on that badge.

A Windows program (a single `.exe`, nothing to install) in ten languages: Français, English, Deutsch, Español,
Italiano, Português, Nederlands, Polski, 简体中文, 日本語 (the "Language" list in the window).

## Supported readers

Any **PC/SC** NFC reader Windows knows (the "Smart Card" service): ACR122U, ACR1252U, Sony RC-S380…
The ACR122U is the most common one; not every other reader has been tried.

## Badges

- **MIFARE Classic 1K** (blank, factory key): can receive a code (sector 0, like an Aime card) and the Aime keys.
- **Aime card or badge already written by Badge NFC**: can be written again or reset to blank.
- **NTAG, FeliCa, Banapass, MIFARE with unknown keys**: cannot be written. The emulators' readers give them a code
  taken from their ID (built into the chip): Badge NFC can register that code on the server.

## How to use it

1. Put the badge on the reader, **Read badge**: badge type, code already on it and, if the server knows it,
   its account and the player's names.
2. **Find a free code**: a random 20-digit code (prefix of your choice) that the server has not given to any card
   yet. Or type your own code, then **Check this code**.
3. *(optional)* **Player name**: kept in the badge record.
4. **Write badge**: the code is written, then read back; it is then registered on the server (an account is
   created), unless the box is unticked or the code already has an account. One account per badge.
5. **Register the ID** (badges that cannot be written only): creates the account of its ID's code.
6. **Reset badge**: sector 0 goes back to blank (factory key). The account stays on the server.
   Nothing is written if the badge's access bits do not allow it; block 0 and the other sectors are never touched.

### Badge record (lost badge)

Every badge written is noted in `badges.csv` (next to the program): date, code, badge UID, account, player names,
machine, player name. The file is never rewritten, only added to; a `badges.csv.bak` copy is made at each start.
Its column names and values stay the same whatever the language.

**Saved badges…** shows that record without the server (sort, search by name, player name, code, UID or date).
**Make a badge again with this code** puts the code back in the window: put a blank badge on the reader,
**Write badge**, and the player gets their account back (no new account is created). **Export…** saves a copy.

## Settings (`BadgeNfc.ini`, created next to the program)

| Key           | What it does                                                                           | Default             |
|---------------|----------------------------------------------------------------------------------------|---------------------|
| `SERVEUR`     | Aimedb server address                                                                  | `127.0.0.1`         |
| `PORT`        | Aimedb port                                                                            | `22345`             |
| `WEB`         | port of the server's `/badge/<code>` page (the account's player names); without it, only the account number is shown | `8088` |
| `CLE`         | Aimedb AES key                                                                         | `Copyright(C)SEGA`  |
| `PREFIXE`     | start of the random codes                                                              | `5`                 |
| `LECTEUR`     | name (or part of the name) of the reader to use                                        | the first one       |
| `ENREGISTRER` | `1`: register the code written on the server; `0`: only write the badge                | `1`                 |
| `LANGUE`      | `fr` `en` `de` `es` `it` `pt` `nl` `pl` `zh` `ja`                                      | Windows' language (else English) |
| `REGISTRE`    | folder (or `.csv` file) of the badge record, e.g. a network share several machines write to; when it cannot be reached, the local record is used | next to the program |

Everything can also be set in the window; settings are saved on closing. Every operation is logged in
`BadgeNfc.log`.

## Good to know

- Codes starting with **3** or **010** are taken as Banapass / chip cards by some servers: avoid those prefixes.
- Writing a MIFARE sector's keys is final if the access bits are wrong: Badge NFC only writes checked values
  (transport configuration `FF 07 80 69`), but try it first on a badge that does not matter.
- Registering an account needs a server that accepts new cards (`allow_user_registration`); otherwise the cabinet
  creates the account the first time the badge is used.

## Building

.NET 8 SDK, Windows:

```
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
```

`BadgeNfc.exe --captures <folder>` saves a picture of the window in every language (to check translations).

## License

GPL v3 (see `LICENSE`).
