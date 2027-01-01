# Seraph Technology Tree

[简体中文](README.md) · [Changelog](CHANGELOG.md) · [Developer guide (Chinese)](API.md)

**Vintage Story 1.22.x** · Mod ID `vssttmod` · Version `26.12.0`

Seraph Technology Tree is an in-game quest book that tracks progress across a shared territory. Press **N** to look up materials, inspect recipes or follow a 3D model through each construction step. Modpack authors can write tutorials in multiple languages, set completion rules and publish updates to everyone online without leaving the game.

## Installation

- **Joining a server** — Place `vssttmod-26.12.0.zip` in your client’s `Mods/` directory without extracting it. The server sends you the book when you join.
- **Hosting a server** — Install the same ZIP in the server’s `Mods/` directory and choose a book below.
- **Single player** — Install the mod once. Use your local game data directory for the server paths below.

| Book | How to enable it | First chapter |
| --- | --- | --- |
| [Starter guide](assets/vssttmod/config/starter.json) with 5 authoring lessons and 4 camp tasks | The server creates this book on startup if no book exists | Write your first book |
| [Original Seraph book](books/seraph/questbook.json) with 33 chapters, 448 progress objectives and 30 reading guides | Install the separate book using the steps below | First Sparks |

### Install the original Seraph book

1. Stop the server. If `ModConfig/vssttmod/questbook.json` exists in the server’s data directory, back it up elsewhere. Replacing it overwrites any custom content you published.
2. Open [books/seraph/questbook.json](books/seraph/questbook.json) on GitHub and choose **Download raw file**. Copy `questbook.json` into the server’s `ModConfig/vssttmod/` directory, creating the directory if needed.
3. Start the server, join and press **N**. Open **Flint Knapping** under **First Sparks**. You can also check the server log for `[vssttmod] 478 cards`.

**From Paths to Streets** covers shaping roads, laying tiles and polishing them in place. **Timber Automation** takes you from a crosscut saw to a water-powered line with three branches. Placing each frame earns territory credit. Use the guides to check assembly and output.

The current pack dropped Vintage Fireworks, so this edition retires the 13 cards in **A Night of Fireworks**. Primitive Survival fireworks still count for **Fireworks**. The 447 returning cards keep their IDs and saved territory progress.

## Playing together

Expand a chapter in the left panel to browse its tasks. The tree on the right shows how they connect. Select **Continue** to follow the suggested route or open any card that interests you. You can build ahead of the suggested order.

**Players with building rights share progress within a territory.** Try **Example · First night** in the starter guide. One player builds a campfire while another sets up a bed and a chest. Together they earn **Camp complete**. The three actions can happen in any order, but all must take place in the same territory. Progress stays recorded even if you remove a structure later.

- Vanilla claims work by default. If Seraph Civilization Simulation is installed, tribe territories take priority. Visitors and players in the wilderness can browse the book.
- A gold border marks a task your territory has completed. Open a combined task to see which requirements remain. Chapter totals exclude reading tasks and unavailable tasks.
- The book records actions in the world. It leaves recipe access unchanged and grants no item rewards.

| Goal | Controls |
| --- | --- |
| Move around the tree | Drag to pan, scroll vertically or hold **Shift** while scrolling to move horizontally. |
| Check materials and recipes | Select an item icon to open the handbook. Hover over a rotating recipe to pause it. |
| Inspect a structure | Drag the model to rotate it. Use the arrows below it to step through construction. |
| Find a command | Open **Commands** and search by name or purpose. Choose **Insert** to edit the arguments in chat, then press Enter to send. |

## Write and publish tasks

Authors with `controlserver` permission can press **N** and select **Edit** in the right title bar. Select **Edit** from an open task to work on that task directly.

1. Select **+ Chapter**, enter a name and choose **Apply to draft**. The new chapter starts with a root task. Drag chapters to reorder them, or expand a chapter to reorder its tasks.
2. Select a card. Choose **Edit task** to change it or **+ Branch** to add a child. Enter the objective under **Task** and describe the materials, steps and outcome under **Tutorial**.
3. Open **Rules & items**. For a campfire task, set **Trigger** to **Structure** and click **Pick…** beside **Matching codes**. Search for “firepit”, select the states you want and confirm. Any selected state counts. You can also enter `game:firepit-*` to match all vanilla firepit states.
4. Select **Apply to draft** to preview your changes, then **Publish** to update everyone online. The server keeps the previous book as `questbook.json.bak` in the same directory.

**Drafts last only for the current session.** Press **N** to hide the book and resume editing later. **Esc** closes one menu or window at a time. Closing a form discards unapplied changes. Publish before disconnecting to keep your work.

### Add translations

In a chapter, task or introduction form, open **Language → + Add language**. Pick an installed language or type a code such as `ja` or `pt-br`. Enter the translation and apply it to the draft to make the language available throughout the book.

Readers see text in their game language. All translations share task IDs, branches and triggers. The book uses [fallback text for individual missing fields](API.md#语言文件). The interface supports English and Simplified Chinese.

## Troubleshooting

| Symptom | What to check |
| --- | --- |
| The starter guide still appears after installing the original book | Check the server path `ModConfig/vssttmod/questbook.json`. Restart after replacing the file. |
| The starter guide is read-only and the log says `using read-only starter` | The server kept the file it could not load. Check the error, repair the file or restore a backup, then restart. |
| A structure already exists but the task is incomplete | Check the claim boundary and building rights. **Structure** can detect nearby blocks by default. **Place** requires a new placement. |
| A card says **Unavailable** | Check that the server loaded the target block, item or entity. A combined task is unavailable if any requirement is unavailable. |
| Someone else published a newer version | Copy the text you want to keep, exit the editor and reopen the latest book before reapplying your changes. |

## Configuration and development

Use `ModConfig/vssttmod.json` to set territory provider priority and the number of nearby blocks to check per scan. Restart after editing. See the [sample configuration](examples/vssttmod.json), [provider example](examples/TerritoryProvider.cs) and [book format (Chinese)](API.md#添加科技卡片).

<details>
<summary>Build and verify from source</summary>

Install the .NET 10 SDK, PowerShell 7 and Vintage Story. Set the example path to your game installation and run these commands from the repository root. The final step requires Python 3.

```powershell
$env:VS_GAME = 'C:\Games\Vintagestory'
./build.ps1 -RunTests -TestModsPath ''
python -X utf8 scripts/verify-package.py artifacts/vssttmod-26.12.0.zip
```

The ZIP and manifests go into `artifacts/`. Git tracks `books/seraph/questbook.json` separately, so you can clear the build directory safely. These commands skip automatic installation. See [development and testing (Chinese)](API.md#开发与验证) for more checks.

</details>

© 2026 HansJack. All rights reserved. The original code and documentation require written permission for redistribution. See the [license](LICENSE) and [asset credits](ASSET-CREDITS.md).
