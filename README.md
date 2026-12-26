# Handy Text Rules

Rewrite what you dictate with [Handy](https://github.com/cjpais/Handy) before it's pasted, using rules in a plain text file: spoken punctuation, word swaps, spacing control and regular expressions.

```text
You say:  hello comma how are you question mark
You get:  Hello, how are you?
```

This is an unofficial add-on for Windows. It isn't affiliated with Handy.

## Requirements

- Windows 10 or 11
- Handy (tested with version 0.10.3)

## Before you install

The `transcription` file is a small program that **isn't code-signed**:

- **Smart App Control** (Windows 11) will probably block it. There's no way to allow a single app, so using this may mean turning Smart App Control off. That lowers protection for your whole PC, so decide whether it's worth it.
- **Antivirus software** may flag it. If you trust the download, add an exception for that one file, not for a whole folder.

## Install

1. Download the zip file from this repository and extract it. You get two files: `transcription` and `rules.txt`.
2. Quit Handy, including its icon in the system tray.
3. Press `Win + R`, paste this and press Enter:

   ```text
   %APPDATA%\com.pais.handy
   ```

4. Open the `hooks` folder, or create it if it isn't there.
5. Copy both files into `hooks`. If you already have a `transcription` file there, back it up first.
6. Start Handy.

Keep the name exactly `transcription`, with no `.exe` or other extension. Make sure there's no `transcription.exe` in the same folder, or it may run instead.

If you use the portable version of Handy, put the `hooks` folder in its data folder instead.

**Test it:** open Notepad and dictate "hello comma world period". You should get `Hello, world.`

## Default rules

| Say | Get |
|---|---|
| period, full stop | `.` |
| comma | `,` |
| colon | `:` |
| semicolon | `;` |
| question mark | `?` |
| exclamation mark, exclamation point | `!` |
| open paren, open parenthesis | `(` |
| close paren, close parenthesis | `)` |
| open quote | `"` |
| close quote, end quote, unquote | `"` |
| slash, forward slash | `/` |
| backslash, backward slash | `\` |
| hyphen | `-` |
| new line | line break |
| new paragraph | blank line |

To get the word itself, say "literal" first, as in "literal comma". Command words right after "a", "an" or "the" are also left as words. Neither applies to `[replace]` or `[regex]`.

## Write your own rules

Edit `rules.txt` in Notepad and save. Changes apply to your next dictation, with no restart.

**Every line runs in order, from top to bottom**, and each one sees the result of the lines above it. A section name sets what the lines below it do. You can use any section as many times as you like.

Comma-separated words on one line are **not** separate steps. They're matched together in a single pass, as explained under [Word rules](#word-rules).

| Section | What it does |
|---|---|
| `[replace]` | Swaps words, keeping the spacing and punctuation around them |
| `[attach]` | Removes space before, joining the word before; tidies punctuation |
| `[open]` | Removes space after, joining the word after |
| `[close]` | Like `[attach]`, but keeps a `.` `?` or `!` already there |
| `[join]` | Removes space on both sides |
| `[break]` | Starts a new line and capitalizes the next word |
| `[regex]` | Rewrites or removes anything a regular expression matches |

### Word rules

In every section except `[regex]`, a line is `spoken words, other spoken words = result`. Words are matched whole and ignoring case, so add plurals separately.

```text
[replace]
gelato = frozen yogurt

[attach]
ellipsis = ...
```

Order matters between lines, but not within one:

- **Same line:** all the comma-separated phrases are matched at once, so the order you list them in makes no difference. Where two could match at the same spot, the longer one wins. The line doesn't recheck its own results.
- **Different lines:** the upper line finishes first. Put longer phrases above shorter ones they contain, such as "backward slash" above "slash".
- A swap can feed a later line. With `karma = comma` under `[replace]` near the top, saying "karma" types `,`.

Commas separate phrases only on the left of `=`. In the result they're ordinary text, as in `my sign off = Thanks, Sam`.

### Regex rules

A line is `pattern => result`, using .NET regular expressions. Matching ignores case unless the pattern starts with `(?-i)`. Leave the result empty to remove the match, or use `$1` to reuse a captured group.

```text
[regex]
[ \t]*\bstart aside\b.*?\bend aside\b[.,]? =>
(\d+) dollars => $$$1
```

The first line removes everything from "start aside" to "end aside". The second turns "5 dollars" into "$5". To match across line breaks, start the pattern with `(?s)`.

Where you put a `[regex]` section decides what it sees: at the top it sees your dictated words, at the bottom it sees the finished punctuation.

### Also good to know

- In a result, `\n` is a new line, `\t` is a tab, `\s` is a space and `\\` is a backslash.
- Lines starting with `#` are ignored, as are lines that don't fit the format, including invalid patterns.
- Without `rules.txt`, your text is left unchanged.

## Troubleshooting

If nothing changes:

- Check that both files are in the `hooks` folder and are named exactly as above.
- Check whether Windows or your antivirus blocked `transcription`.
- Search `%LOCALAPPDATA%\com.pais.handy\logs\handy.log` for `Transcription hook`.

Handy's history shows the original words. Only the pasted text is changed.

## Build from source

You only need this to change the program itself. Editing `rules.txt` doesn't require it.

1. Put `TextRules.cs`, `build.ps1` and `rules.txt` in the same folder.
2. Open PowerShell in that folder and run:

   ```powershell
   powershell -ExecutionPolicy Bypass -File .\build.ps1
   ```

The script uses the C# compiler included with Windows, runs the tests and installs `transcription` into Handy's `hooks` folder, creating the folder if needed. It replaces any `transcription` file already there. It copies `rules.txt` only if the folder doesn't have one, so your changes are kept. Smart App Control or antivirus software may block the build.

For portable Handy, add `-HooksDir "path\to\hooks"` to the command.

## Uninstall

Delete `transcription` and `rules.txt` from the `hooks` folder.
