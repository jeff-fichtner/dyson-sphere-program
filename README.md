# Dyson Sphere Program

Factory plans and a version-controlled blueprint library. Later, an MCP server that lets
Claude read the game and build in it. The goal and the ideas behind it are in
[direction.md](direction.md); the choices still open are in [decisions.md](decisions.md).

## Layout
| Folder | What goes there |
|---|---|
| `plans/` | One markdown file per factory plan, named `YYYY-MM-short-name.md` (copy `plans/_template.md`). Screenshots in `plans/screenshots/`. |
| `blueprints/library/` | **Master copies** of your own blueprints, one `.txt` file each. Subfolders are fine; the game's blueprint folder uses them too. |
| `blueprints/wip/` | Blueprints still being iterated on. |
| `blueprints/imported/` | Other people's blueprints. Add a line to `imported/CREDITS.md` for each. |
| `tools/` | Scripts. None yet. |
| `saves/` | Optional manual save backups (gitignored). |
| `mods/` | Notes and links about mod work. |
| `direction.md` | The goal, and the ideas carried over from the Satisfactory project. |
| `decisions.md` | Choices: the open ones, and the decided ones with what was passed over. |

## Where the game keeps things
- Saves: `%USERPROFILE%\Documents\Dyson Sphere Program\Save\` (`.dsv`)
- Blueprints: `%USERPROFILE%\Documents\Dyson Sphere Program\Blueprint\` (`.txt`, in folders)

## Blueprint files
A blueprint file is a single line: a header, a compressed payload, and a checksum. A change
made by hand breaks the checksum, so edit blueprints in the game or with a tool that
re-signs them. Git treats them as binary so line endings are never touched.

## Not here yet
- A script to sync blueprints between this repo and the game's blueprint folder.
- The MCP server. Its language, and how it reads saves, are open questions.
