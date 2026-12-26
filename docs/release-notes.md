# Release notes

Player-facing release text. Every setting and its cost lives in `docs/usage.md`.
This is the first public release. Earlier private builds are not published.

## 0.2.1

This patch publishes the downloadable zip. Play and server behaviour are the
same as 0.2.0.

## 0.2.0

First public release.

### What you can do

Nothing is needed to play. This mod adds no block, no item and no mob, and there is nothing to
learn. One command is open to you if you are curious how your world is being looked after:

```
/saveguard status              how the server is being saved right now
```

It answers who is online, when the world was last written, and how long the gap to the next
write is. It also says whether rolling history is on or off, how many copies are kept, and how
many older copies are already on disk. Everything else in the command belongs to whoever runs
the server.

### What you notice

1. When the last player stops playing, whether they quit, timed out or were dropped, the
   world may be written to disk shortly afterwards. A very short visit, or a save that
   just happened, can skip that write.
2. The plain game's five-minute autosave stays off unless the operator turns it back on.
   That hold applies both while people are playing and while nobody is connected. The
   world is still written on a slow schedule, about once a day on the shipped settings.
3. While you are playing, the world, chat and inventory stay the same.
4. If rolling history is on, the extra copies are files on the server disk. Players do not
   restore them from chat.

### What it does

It owns one decision: when the world gets saved. Every save it starts is the game's own
autosave routine, so nothing about what a save contains or how it is written has changed.
Only the timing did.

The reason is the disk. A server that runs around the clock used to write the whole world
288 times a day, nearly all of it over a world nobody was looking at.

Rolling history is optional and stays off unless whoever runs the server turns it on. Until
then the server keeps one world file. Each save overwrites that file.

With rolling on, every world save first copies the live world file aside, then writes the new
save over the live file. The live file stays in the same place the whole time. The copies sit
beside it as `worldname.vcdbs.roll2`, `worldname.vcdbs.roll3`, and so on.

The shipped keep count is 3: the live save plus two older copies. After the next save, the
oldest copy is dropped so the count stays at 3. The owner can raise that count up to 10.

Rolling does not change when saves happen, and it does not change what a save contains. It
only keeps older copies of the same world file.

### What it means if the server stops badly

A save is the only thing that keeps positions, inventories, claims and the world clock. If
the server dies, the world goes back to the last write of the live file.

1. With the shipped settings that gap is about a day of real time, so a long session where
   nobody else logged out can cost that session.
2. Logging off cleanly is the usual save point: the last player out can trigger a write.
3. Whoever runs the server can tighten that gap to an hour, or put the plain game's own
   autosave back, whenever they want. It is their choice, and it is worth asking them how
   long the gap is on this server.

Rolling helps when that latest write is the problem: a corrupted save, a save taken at a bad
moment, or a world the owner wants to rewind one or two saves. Whoever runs the server stops
the world, copies a `.roll` file back onto the live save, and starts the server again. There
is no in-game restore command.

With rolling off, the server keeps only the live world file.

### For whoever runs the server

The command opens at chat level, so a player gets the read forms and nothing more. The forms that
change something answer one refusal line without the server's control rights:

```
/saveguard status              open to any player: what is in force, and why the last decision went that way
/saveguard autosave            open to any player: the interval in force and who owns it
/saveguard save                control rights: ask for one save now
/saveguard autosave on         control rights: hand the plain game's autosave back
/saveguard autosave off        control rights: hold it off for this session
/saveguard rolling status      control rights: keep count and each history file's write time
/saveguard rolling on          control rights: start keeping history on the next world save
/saveguard rolling off         control rights: stop keeping new history; files already on disk stay
/saveguard rolling keep 3      control rights: how many copies to keep, live save included, from 2 to 10
```

The server console carries every right, so all forms work there. The settings file is written with
sensible defaults on the first boot, so an untouched install does what the section above describes.

Disk use grows with the world size times the keep count. Turning rolling off leaves the older
files on disk. The rolling forms persist across a restart.
