# Tiles from other people

Let anyone add a tile to Capsule without letting anyone's code into Capsule.

## The risk

Capsule holds sign-in tokens in memory, can decrypt your Notion and Google secrets, and answers Claude's and Codex's
permission requests. .NET Framework has no safe way to run a stranger's code inside a program: a plugin DLL, or a script
Capsule ran itself, could read those tokens and press Allow. A separate plugin process with fewer rights would be safer,
but it needs a sandbox, a protocol and signing, and Capsule would still be the program that starts it.

## The decision

A tile is a file, not a program. It says what to show, as JSON, in `%USERPROFILE%\.capsule\tiles\`. Capsule reads it and
draws it with its own controls. A tile that changes needs something to rewrite its file: a script, a scheduled task, or
any program you choose to run. Capsule never starts it, and it needs no connection to Capsule.

| A tile file can | It can't |
|---|---|
| show a title, up to 8 rows, bars, a note and a time | run code, or name a program to start |
| open an https link in your browser when you click it | open a file, or a `claude://`, `codex://` or any other kind of link |
| change whenever its file changes | make Capsule fetch anything, read another file, or send anything |
| sit on the Tiles tab once you switch it on | show on Home, on the capsule or on a card, make a sound or notify you |

## Against being fooled

- A new file is off until you switch it on in **Settings → Connections → Tiles**. The switch goes with the file's name.
- Each tile names its file in its corner. Capsule writes that, not the tile, so a tile can't pass as part of Capsule.
- A link shows the site it opens, taken from the address itself and in plain ASCII, whatever its text says. The browser is
  given that same ASCII name. A name that .NET and browsers read differently (`straße.de`) is refused.
- Bars can be green, yellow, red or grey. Amber stays Capsule's: it means something waits on you.
- Text is cut to a length and loses control characters, the marks that reverse text, and more than four accents on a letter.
- Limits: 20 files, 32 KB each. A shortcut to another file (a symbolic link) is refused.

## What this doesn't solve

A program you run to fill a tile has your rights, as any program you run does. It could read your sign-in files without
Capsule. So the README asks people to share tile files and readable scripts, not programs.

It also means no tile updates by itself. Letting Capsule fetch a tile from a web address was left out: it would tell that
site when you use your PC, and break the promise that Capsule connects only to the services it lists. If people ask for
it, it can come later, with each address approved on its own.

## The file

```json
{
  "capsule_tile": 1,
  "title": "Golf",
  "by": "Alex",
  "rows": [
    { "text": "Handicap", "value": "18.2" },
    { "text": "Range sessions", "value": "3 of 5", "bar": 60, "color": "green" },
    { "text": "Book a tee time", "link": "https://example.com/tee-times" }
  ],
  "note": "Resets on Sunday",
  "updated": "2026-12-26T10:00:00Z"
}
```

`capsule_tile` and `title` are required. A field Capsule doesn't know is ignored, so the format can grow. A higher
`capsule_tile` number means the file needs a newer Capsule, and Settings says so.
