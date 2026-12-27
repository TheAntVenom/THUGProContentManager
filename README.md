<div align="center">

<img src="images/icon.png" width="110" alt="A skateboard">

# THUG Pro Content Manager

**Have more levels, skaters and parks than THUG Pro can list? Pick which ones it shows.**

![Windows](https://img.shields.io/badge/Windows-app-1f6feb?style=flat-square)
![THUG Pro](https://img.shields.io/badge/THUG_Pro-supported-2ea043?style=flat-square)

### [⬇️ Download the latest version](../../releases/latest)

<img src="images/levels.png" width="700" alt="The Levels tab: a list of mirrored levels with tick boxes, a counter out of 80, and an Apply button">

</div>

<br>

THUG Pro's menus only fit so much. Once you have more than that, some of your content won't show up. This small app lists everything you have, lets you tick what you want in the game, and moves the rest out of the way. **Nothing is deleted unless you ask.**

## 🛹 How to use it

1. Download **`THUGProContentManager.exe`** from [Releases](../../releases/latest) and put it anywhere you like.
2. Close THUG Pro.
3. Open the app and tick what you want on each tab. If THUG Pro isn't in its usual folder, the app asks you to pick `THUGPro.exe` first.
4. Click **Apply**. It covers every tab at once.
5. Start the game.

Changed your mind? **Undo last** reverses the last Apply or import, as long as the app is still open.

> [!TIP]
> Use **Find** and **Show** to narrow the list down, then **Tick all shown** or **Untick all shown** to change a whole group in one go. A tab with a `*` has changes you haven't applied yet.

## 📥 Importing

Click **Import**, or drop files onto the window. You can pick as many folders, archives (`.zip`, `.rar`, `.7z`) and single files as you like in one go. The app looks through all of them, including archives inside folders, and lists every level, skater, park and trick it finds:

| Status | What it means |
|---|---|
| **New** | You don't have it yet. |
| **Adds files yours is missing** | You have the level, but not all of its files. These will complete it. |
| **Files missing** | The download isn't complete, so the level probably won't load. |
| **Already up to date** | It's the same as yours. |
| **Different from yours** | Yours has the same name but isn't the same. For levels, the app asks if you want to replace yours. |
| **Different from yours, skipped** | It can't replace yours. Hover over it to see why. Skaters, parks and tricks are always skipped, as they may be someone else's with the same name. |

Tick what you want and click **Import**. Levels come in with their sounds and models. Everything new starts turned off, so a big map pack can't push you over a limit: tick what you want in the game, then **Apply**. **Undo last** takes away exactly what the import added.

**Replacing levels:** all of a level's main files are swapped together, or none are. A level that's on stays on, and one that's off stays off. Sounds and models you already have stay as they are, because other levels may use them. New ones are added.

The old version waits in a `Replaced levels` folder next to `User`, so **Undo last** can bring it back. When you close the app, or once Undo last no longer covers it, that folder goes to the Recycle Bin. To get the old version back later, restore the folder and import it.

> [!NOTE]
> The app can't tell whether a level, park or skater is safe. Only import things from people you trust.

Older versions of Windows may not open `.rar` and `.7z` files. If that happens, extract them yourself and import the folder. Music packs aren't imported.

## 🗑️ Deleting

Click a row to select it (hold **Ctrl** or **Shift** for more than one), then click **Delete selected** or press the **Delete** key. It goes by the rows you've highlighted, not the ones you've ticked. The app shows you the names and asks if you're sure first.

Deleted files go to the **Recycle Bin**, so you can restore them from there. **Undo last** can't bring them back, or undo anything from before the delete.

Deleting a level also deletes its archives and level folders, unless another level uses them. Its sounds and models stay, because the app can't tell which levels need them.

## 📋 The limits

| Tab | The game shows |
|---|---|
| **Levels** (imported) | 80, but see below |
| **Skaters** | 75 |
| **Parks** | 60, in the Free Skate list |
| **Tricks** | 75 |

The app counts as you tick, and won't turn on more than the game can show.

> [!WARNING]
> **Game crashing with lots of levels?** THUG Pro's limit is 80, but it may crash before that: one player reported crashes with 76. Try to keep it to 70 or fewer. The app warns you above that, but still lets you go up to 80.

> [!IMPORTANT]
> **Can't save a park online?** The online **Save Park** menu lists your skaters *and* parks together, and stops at 75. If you have 75 or more of the two combined, you can't save a park there. The **Both** counter on the Skaters and Parks tabs keeps track: it turns orange when that list is full and red when it's over.

## 📁 Where things go

Whatever you untick moves to a sub-folder called `Disabled`, where the game doesn't look. You can type any other folder name to sort things your own way, such as `Skateparks` or `Old`. Everything stays on the app's list, whichever folder it's in.

| What | Where it lives |
|---|---|
| Levels | The `User` folder next to `THUGPro.exe` |
| Skaters, parks and tricks | The `Save` folder next to `THUGPro.exe` |

THUG Pro is usually in `%LOCALAPPDATA%\THUG Pro`, and the app looks there by itself. **Installed it somewhere else, or have more than one?** Click **Game folder...** and pick the `THUGPro.exe` you play with. The app remembers it. If it's in a protected folder, such as `Program Files`, you may need to run the app as administrator.

## 🛡️ Keeping your files safe

- **Nothing is overwritten without asking.** If a file with the same name is in the way, the app leaves it alone, unless you chose to replace that level.
- **Deleting asks first**, and uses the Recycle Bin. If something won't fit in there, Windows asks before deleting it for good.
- **All or nothing.** If a file can't be moved, the app puts everything back the way it was.
- **No half-moved levels.** Custom levels can share sounds and models, so turning a level off only moves the small files that put it on the game's list. The rest stays where it is, ready for when you turn it back on.
- **Missing files are pointed out.** Levels without their main files are marked in red, and the app asks before turning them on.
- **It waits for the game.** Nothing is moved or deleted while THUG Pro is open.

The app doesn't go online. The only thing it remembers is where THUG Pro is, if you picked a folder yourself.

<details>
<summary><b>📦 Already moved level files by hand?</b></summary>

<br>

If you put level data in a folder inside `User\Data`, such as `User\Data\UNUSED\Pre`, the app finds it. When you turn a level on, it brings back that level's archives and level folders, along with any sounds and models stored there. Music stays where you put it.

Levels in any sub-folder of `User` are listed too, including ones that only have a `.level.dat` file.

</details>

<details>
<summary><b>🧹 How to remove it</b></summary>

<br>

Turn on anything you want back in the game, then delete the app. If you picked a game folder yourself, it's remembered in the registry under `HKEY_CURRENT_USER\Software\THUG Pro Content Manager`, which you can delete too. You can also move files out of the `Disabled` folders by hand.

</details>

<details>
<summary><b>❓ Why does Windows warn me about it?</b></summary>

<br>

The app isn't signed, so Windows may say it's from an unknown publisher. If you'd rather not trust the download, all of the code is here and you can build it yourself.

</details>

<details>
<summary><b>🔧 Building it yourself</b></summary>

<br>

There's nothing to install: it uses the C# compiler that comes with Windows. Run:

```
build.bat
```

This runs the tests and then makes `THUGProContentManager.exe`.

To try it on a copy of your files, give it a folder with THUG Pro's `User` and `Save` folders in it:

```
THUGProContentManager.exe "C:\path\to\copy"
```

</details>

## 📄 License

[MIT](LICENSE)

---

<div align="center">

Want to play online too? See [tLTHUGPro Connect](https://github.com/TheAntVenom/tLTHUGProConnect).

This was built with a lot of help from AI.

A fan project, not connected to Activision, Neversoft, or the THUG Pro team.

</div>
