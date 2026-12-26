# One-Click Cleaner

**Laptop ki storage full? Open this once and it clears the leftover files, then tells you how much space came back.**
Free. For Windows 10 and 11 laptops, not phones. Nothing to set up.

![The app after cleaning a laptop: 14.3 GB freed](screenshot.png)

*Replay of the first run on 24 December. Yours may free much less.*

On the laptop it was made for, two runs freed 14.3 GB and 7.2 GB.

## Get it

1. On your laptop, open [the download page](../../releases/latest) and click `OneClickCleaner.exe`.
2. Open the file. **It starts cleaning straight away.**

## Read this first

- **Deleting is permanent.** Cleared files do not go to the Recycle Bin.
- **It never looks in** your Documents, Pictures, Desktop or Downloads folders. Passwords and browsing history stay.
- **Windows may show a warning**, because it does not recognise the app yet. If you do not trust a file from a stranger, do not run it. All the code is open on this page.

---

# For the curious

**Want to look first?** This only shows what it would clear and deletes nothing:

```powershell
.\OneClickCleaner.exe /dry
```

## What it clears

| | When |
|---|---|
| Chrome and Edge saved pages | only if the browser has no window open |
| VS Code saved files | only if VS Code is closed |
| Old Python (pip) and Node (npm) downloads | older than 1 day; they download again when needed |
| Temporary files | untouched for 3 days and not in use |
| Crash reports | older than 7 days |

If Chrome or Edge is running in the background with no window, the app asks it to close first.

## What it leaves alone

- Your passwords, cookies and browsing history
- Your Documents, Pictures, Desktop and Downloads folders: it never looks there
- Anything in the temporary folder that is a common document, photo, video, code or database type
- The Recycle Bin: it shows the size and leaves the choice to you

## Good to know

- Some of it comes back as you browse. That is normal.
- It needs Windows 10 or 11. It does not ask for administrator rights and does not use the internet.
- It writes a `log.txt` next to itself, listing what each run cleared.

## Build it yourself

Nothing to install: it uses the compiler that comes with Windows.

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1 -Test
```

`-Test` also runs 33 checks in a throwaway folder, including that logins and documents survive. One
check starts a hidden Chrome of its own to confirm it closes cleanly.

Made with the help of AI. [MIT licence](LICENSE): use it, change it, share it, at your own risk.
