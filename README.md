# FFXIV IME Bridge

Type Japanese in the Final Fantasy XIV chat box and its other text fields on Linux, using fcitx5.

A Dalamud plugin. It shows what you are composing, candidate list included,
right in the game's own chat box, and places the finished text there for you
to send with Enter. The game's other text fields, one-line and multi-line, such as the market board
search or a macro name, work the same way, and two settings choose which of them do.

![Composing ポテチを取り、たべる！ in the Party chat box, with Mozc's candidates above it](docs/images/chat-box.png)

## Why

On Linux the game runs under Wine. When `XMODIFIERS` points Wine at fcitx5,
the game window gets fcitx5's own composition window: Japanese can be typed,
but what you are composing and the candidates float in a corner of the
screen, away from the chat box, instead of appearing where you type.

This plugin does not go through Wine for this. It talks to fcitx5
directly over D-Bus, sends it the keys you type into the chat box or a text field, draws the
composition and candidates itself, and writes the committed text into the
field. It never sends chat and never presses Search or Save; Enter is still yours.

## Requirements

- **Linux**, with **fcitx5** running on your session bus.
- **Mozc** installed (the `fcitx5-mozc` package on most distributions) and
  added to fcitx5's input method group (fcitx5 Configuration → Input Method).
  The plugin checks for it when it loads and stays off without it.
- **XIVLauncher.Core** with **Dalamud at API 15**.

On Windows the plugin loads and does nothing.

### Keep fcitx5's XIM away from the game

If `XMODIFIERS` is set in your environment (`@im=fcitx`, as the Arch wiki's
fcitx5 setup does), Wine connects the game window to fcitx5 over XIM, and
fcitx5 then takes your keys before the plugin sees them: Ctrl+Space switches
fcitx5's own popup to Mozc instead of the plugin, and the Indicator stays `A`.
In XIVLauncher, open **Settings → Troubleshooting** and tick **Hack:
XMODIFIERS="@im=null"**. This applies to the game only. Every other app keeps
fcitx5. If `XMODIFIERS` is set, the plugin says so in chat when it loads.

`GTK_IM_MODULE` and `QT_IM_MODULE` don't matter to the game; leave them as
they are.

## Install

1. In game, open **Dalamud Settings** (or `/xlsettings`) → **Experimental**
   → *Custom Plugin Repositories*, and add this URL:

   ```
   https://raw.githubusercontent.com/niku-0/ffxiv-ime-bridge/main/repo.json
   ```

   Click the **+** next to it, tick **Enabled**, then **Save** at the bottom.
2. Open **Dalamud Plugins** (or `/xlplugins`), search for **FFXIV IME
   Bridge** and install it.

When it loads, chat says `IME Bridge: fcitx5 reachable, forwarding off` (on
later loads, forwarding is as you left it). If it says `fcitx5 not reachable,
disabled` instead, see [Troubleshooting](#troubleshooting).

## Use

1. Click into the chat box, or into one of the game's other text fields that
   is ticked in the settings (see **Which fields**).
2. Press the **Toggle Key**: `Alt` + the key left of `1` by default (`Alt+§`
   on a Nordic layout, ``Alt+` `` on US). Chat says `IME Bridge: forwarding
   on` and the Indicator appears left of the channel name.
3. The Indicator shows `A` at first: the plugin's input starts on your
   keyboard layout, like any new fcitx5 window. Switch to Mozc with fcitx5's
   own switch key (Ctrl+Space by default); it turns to `あ`. If it stays
   `A` and fcitx5's own popup appears instead, see [Keep fcitx5's XIM away
   from the game](#keep-fcitx5s-xim-away-from-the-game); otherwise check
   that key under fcitx5 Configuration → Global Options.
4. Type. The composition appears at the cursor with Mozc's candidates.
   Space converts, the arrow keys and Space move through candidates, and a
   click on a candidate picks it. Enter commits the text into the field.
5. In the chat box, press Enter again to send, as always. In another field, use
   the window's own button or key.

**Which fields.** The game says for each text field whether an input method is
allowed, and the plugin follows it: a field with that flag off, such as a
character name, and Keybound Brawler's input stay plain. Multi-line fields such as
letters, macro text and the search comment compose too, on the line the cursor
is on. In macro text a slash at the start of a line passes through as plain text, as in
an empty chat box.

Forwarding is one switch (**Forward typing to fcitx5** in the settings), and two
checkboxes under it choose which text fields it reaches besides the chat box:

- **Game and system**: searches such as the market board and Crafting
  Log, the Support Desk, and share codes. The game searches in its own language,
  so this starts on only with a Japanese client.
- **Player and social**: text that people write, such as Party Finder,
  letters, macros, Free Company messages, and your own names and notes. It starts
  on.

A field whose box is unticked takes plain letters, as if Forwarding were off, and
the Toggle Key does nothing there.

Clicking out of the field, clicking into another one or alt-tabbing away
cancels a composition that is not committed yet. Text that would not fit the
field's limit (the chat box's is 500 bytes, about 166 Japanese characters; a
multi-line field also has a line limit) is
refused rather than cut off, and chat tells you by how much.

**Toggle Key.** It only acts while the chat box or a ticked text field is focused, and the game
never sees it. It is matched by the key's position on the keyboard, not by
the character it types, so the default names the same physical key on any
layout. To rebind it, open the settings (the cog on the plugin's
`/xlplugins` entry, or `/imebridge`), press the button beside **Toggle Key**
that shows the current key, and then the new chord; Escape cancels. It needs at
least one of Ctrl, Alt or Shift.

**Slash commands.** While the chat box is empty, a `/` and the command word
after it go to the game untouched, so `/tell Name` and then Japanese work
without toggling off. A `/` in the middle of text is ordinary text. The same
holds at the start of a line of macro text; in any other field a `/` is text.

**The Indicator** sits left of the channel name in the chat box whenever forwarding
is on and the chat window is on screen, whether you are typing in the chat box, in
another text field or nowhere. Other text fields have none of their own. It shows:

| Glyph | Meaning |
| --- | --- |
| `あ` | Mozc in hiragana: your typing is composed as Japanese. |
| `A` | Your keyboard layout, or Mozc on direct input: letters go into the field as typed. |
| `!` | Degraded: fcitx5 is gone or not answering, so keys go to the game untouched. See below. |

Mozc's katakana shows `ア` (`ｱ` half-width), its half- and full-width
alphanumeric modes `半` and `全`, and any other fcitx5 input method shows its
initial. The key left of `1` pressed on its own is Mozc's Hankaku/Zenkaku: it
flips Mozc between hiragana and direct input. Mozc's mode is read from
fcitx5's tray icon, so on a desktop without a tray the Indicator shows `あ` for
Mozc in every mode. The settings window can hide the Indicator, or set its
**Style** to **Badge**, like the Windows client's, instead of **Plain あ**.

## Troubleshooting

**`IME Bridge: fcitx5 not reachable, disabled`.** The plugin could not reach
fcitx5 when it loaded and is switched off. Run `/imebridge probe`: it tests the
connection again without changing anything and prints where it stopped, for
example `Ladder stopped at: input-method`, which means Mozc is missing from
fcitx5's input method group. `/imebridge debug` opens the debug window, whose
**Transport** tab lists every step with its details. Once fixed, run
`/imebridge reconnect` (or **Reconnect** in the settings). Clicking into the
chat box or a ticked text field also reconnects by itself, at most every ten seconds.

**The Indicator shows `!`.** Forwarding is Degraded: fcitx5 quit, restarted or
stopped answering, and your keys go to the game as if forwarding were off.
Chat said which when it happened, and the settings show **Not answering** or
**Connection lost**. Forwarding stays on underneath and comes back by itself once
fcitx5 is running again and you click into the chat box or a ticked text field.
After `lost the connection to fcitx5`, that click reconnects (at most every ten
seconds), and so do `/imebridge reconnect` and **Reconnect** in the settings.

**Commands.** `/imebridge` (or `/ime`) opens the settings. `/imebridge toggle
[on|off]`, `indicator [on|off]`, `reconnect`, `probe` and `debug` do what
they say; `/xlhelp` lists them too.

**Reporting a problem.** Open an issue on GitHub with the bug report template.
It asks for the ladder from the debug window's **Copy ladder** button (on the
**Transport** tab, home folder already shortened to `~`), your setup, and what
you typed and what appeared. Please don't attach `dalamud.log` unless asked:
it can contain your chat.

## Tested on

- wine-xiv-staging 10.8, through XIVLauncher.Core with Dalamud 15
- KDE Plasma on Wayland
- fcitx5 with Mozc, Nordic keyboard layout

That is one setup. Other Wine and Proton builds, desktops and input methods
are unverified, and reports are welcome. The plugin reaches D-Bus from inside
Wine through a Unix socket, which works on the build above and may not
everywhere. That socket is the first rung of a planned ladder of ways in; the
next, a small native helper process, gets built once a report shows the first
one failing.

## AI assistance

This plugin was developed with AI assistance, and every behavioural claim in
this repository was verified in-game, except the text fields other than the chat
box and the Indicator while the chat box is not focused, which have not been checked
in the game yet. The tickets that recorded those checks are at the tag `v0.1.2` under
`.scratch/ffxiv-ime-bridge/issues/`.

Building from source: [`docs/dev-plugin.md`](docs/dev-plugin.md).

## Licence

[MIT](LICENSE), © niku-0.
