# BingWallpaper Windows UX review and redesign plan

The first release should let a person answer three questions from the window. Which picture am I looking at?
What will happen if I select this action? How do I get back here, quit, or uninstall?
Keep the WPF app, its system theme, and its offline image history. Put the photograph and its actions together.
Give the window and tray the same names for the same commands.

## What the review found

The review covers the current source, a Debug build, all 77 automated tests, and two runs of the actual WPF windows
with a temporary database, registry hive, and two sample images. The runs started in light and dark mode and exercised
selection, preview, theme resource changes, Settings save and reload, close-to-tray, restore, and Exit.

| Surface | Evidence and consequence | Priority |
| --- | --- | --- |
| Gallery and preview | Both windows specify 900 × 575 and allow only minimize. History and preview share a grid with no column definitions. The preview has a fixed 640 × 360 image and a single-line credit field. The layout cannot adapt to a snapped window or long credits. | High |
| Selecting a picture | Rows show only a thumbnail. The date is a tooltip. The WPF automation peer for a row returned `BingWallpaper.Data.Models.ImageInfo`. A keyboard or screen-reader user needs a title and date to identify each picture. | High |
| Applying a picture | With the selection cleared, the actual **Set Wallpaper** button stayed enabled. Its handler returned silently. A successful apply also gives no in-app confirmation. A failed apply does show an error with a recovery suggestion. | High |
| Image information | **Information** sounds like app help. Its handler opens the selected image URL in a browser. The archive DTO has a separate copyright link, but saved history contains the image URL. Label the actual destination. | Medium |
| History | Startup requests one saved page, ten images by default. The service supports more pages, but the window has no way to request one. To see an older picture in the app, a user must raise the count in Settings and restart. | High |
| Main menu | There is no app menu. The footer distributes Close, two icons, an installed-only update button, and Set Wallpaper across the window. Open folder and Exit require the tray. Photo actions, navigation, and maintenance compete for the same space. | High |
| Tray and window lifetime | Left-click restores the app. Right-click offers Open, Open wallpapers folder, Settings, and Exit. Close and X hide the main window. An installed app opened again from Start attempts to acquire the running app's lock and can show an installation error. A hidden tray icon makes recovery harder. | High |
| Settings and accessibility | Startup, count, and path sit in fixed rows. The checkbox and both text boxes returned empty UI Automation names. **Base Path** requires typing a path. Close discards the draft, while Save can report a partial success if Windows rejects the startup setting. | High |
| First launch and refresh | Sign-in startup defaults to on. Startup always shows the main window. Cached images load before the network pass. A five-minute timer retries. A transient snackbar reports generic failures, even if the user will only see the window later. There is no visible retry or durable last result. | High |
| Startup failure | An unavailable wallpaper folder offers a route to Settings. Malformed settings JSON can fail earlier, before either window exists. Startup logs and rethrows that exception. The user has no equivalent recovery route for this case. | High |
| Slideshow | The README describes a Windows slideshow as a main use. The app supplies the folder, but offers no handoff to Windows Background settings. Setting one wallpaper is a different task. | Medium |
| Installation and removal | The per-user installer registers a Start shortcut and an Installed apps entry. The app exposes no uninstall command. The documented removal journey starts with tray Exit. Running the registered uninstall command while the app holds its lock can fail. | High |
| Updates and errors | Only an installed copy shows the update button. Checking, downloading, and restart preparation change its label. Even a current version opens a modal dialog. A newer release without a recognized asset also returns the same result as no update. | Medium |
| Appearance, language, and input | Both windows already use WPF Fluent resources. The fixture found focus styles and system color changes. History dates use an app-wide forced `en-GB` culture. The app, both window titles, and tray use two spellings of the product name. Some labels and errors depend on hover, icons, or technical terms. | Medium |

Implementation evidence is in the [gallery](../src/Wallpapers/MainWindow.xaml),
[gallery commands](../src/Wallpapers/MainViewModel.cs), [history query](../src/Wallpapers/BingDownloaderService.cs),
[Wallpaper setup form](../src/Settings/WallpaperSetupWindow.xaml),
[Wallpaper setup commands](../src/Settings/WallpaperSetupViewModel.cs),
[startup and shutdown](../src/App.xaml.cs), [tray menu](../src/Infrastructure/Windows/TrayIcon.cs),
[installation](../src/Infrastructure/Windows/WindowsInstallation.cs), [startup configuration](../src/Program.cs),
and [release check](../src/Infrastructure/Windows/ReleaseUpdates.cs).

## Plan 1 · Make the window and tray predictable

Keep native window controls and put the app commands in the system tray menu. Keep the gallery
focused on the selected photo. Preserve keyboard access to refresh with **Alt+R**.
[Microsoft menu guidance](https://learn.microsoft.com/en-us/windows/apps/develop/ui/controls/menus-and-context-menus)

| Location | Proposed commands in display order |
| --- | --- |
| Tray left-click or default Open action | **Open BingWallpaper** restores the same window and selection. |
| Tray right-click | **Open BingWallpaper**, **Hide to tray** / **Refresh wallpapers**, **Open wallpapers folder**, **Settings** / **Manage app** / **Exit BingWallpaper** |
| Tray Manage app submenu | **Check for app updates**, **Uninstall BingWallpaper…**. Show this group for the installed copy. |
| Selected picture | **Set as wallpaper** beside the preview. Offer **Show in folder** and **Open image on Bing** as secondary actions. |

Each slash in the table denotes a separator. Keep **Exit** last. Uninstall takes two menu selections and has its
own confirmation. Route shared commands to the same handlers and availability state. A refresh click joins the
active pass. Reopening from the tray preserves the selection and any unsaved Settings draft. Give the icon a short
status tooltip, for example “BingWallpaper · Wallpaper folder unavailable.” Show the same error with a recovery
action in the window. Windows can place the icon in overflow or suppress its notifications.
[Windows notification area guidance](https://learn.microsoft.com/en-us/windows/win32/shell/notification-area)

Remove the footer **Close** button after **Hide to tray** is available. Keep X as hide. Explain once, in the window
before the first hide, that background downloads continue and that Start or the tray reopens the app. Make a normal
second launch from Start activate the running window. Keep maintenance and update invocations on their existing paths.
At sign-in, start in the tray when the user has enabled startup. A deliberate launch should open the window.
Distinguish these launch reasons when writing and removing the Windows startup entry, including older entries.

### Uninstall from a running app

1. The tray menu opens an owned confirmation. Use **Uninstall BingWallpaper?** and “Your wallpapers, settings,
   and image history will stay on this PC.” Offer **Cancel** and **Uninstall**. Give Cancel initial focus and Escape.
2. Cancel keeps the current window or tray state. While an update downloads or restarts, disable Uninstall in the
   tray menu and show the reason. On confirmation, prevent a second maintenance action and finish or cancel wallpaper
   work through the existing shutdown path. If Settings has an unsaved draft, offer to return to it before exit.
3. Use the running installed process to start the existing maintenance helper and pass its own process ID.
   The helper already waits for that process to exit before it acquires the lock. Start the helper successfully
   before committing to exit. If launch fails, restore refresh and commands, show the error, and allow retry.
4. Keep the Windows Installed apps entry working. Check both removal paths in a disposable Windows profile.
   Verify executable, helper, shortcut, uninstall entry, and the matching startup entry are removed. Compare
   settings, history, and JPEGs before removal and after reinstall, including a custom wallpaper folder.

## Plan 2 · Make the photo library the main window

Use the system title bar and a resizable grid. The wide layout below shows one selected picture.
The date describes the saved picture. “Latest saved” is a safe label if today's download has failed.

```text
BingWallpaper
Saved wallpapers              Selected photo
[thumbnail]  Forest lake      ┌─────────────────────────────────────────┐
             4 December       │                                         │
[thumbnail]  Snowy ridge      │              Image preview              │
             3 December       │                                         │
Load older wallpapers         └─────────────────────────────────────────┘
                              Forest lake
                              4 December · Photographer / credit
                              [Set as wallpaper]   Show in folder   …
```

- Let the preview grow with the window and preserve the image aspect ratio. Wrap the credit and keep it selectable.
  At narrow widths, stack the preview and library or switch between them with a labeled Back action. Keep the selected
  image, scroll position, focus, and primary action when the layout changes.
- Add visible titles and localized dates. Use the headline and full date as the accessible name of each row. Give the
  list a name. Keep the selection cue visible without relying on color alone. Decode thumbnails at display size and
  virtualize offscreen rows. Reading a large archive should not require decoding every full-size JPEG.
- Replace **Initial Loading Image Count** in Settings with **Load older wallpapers** at the end of the list.
  Honor sensible existing values for the first page, bound invalid values, and preserve legacy SQLite and JSON
  settings. Load subsequent pages in stable date and ID order. Serialize reads with refresh on the shared EF context.
  A new download during paging must neither duplicate nor skip a row or move the user's selection.
- Remove the **Information** icon. Keep its useful operation as **Open image on Bing**. This works for old rows with
  an image URL. **Show in folder** selects the actual JPEG, including older images in a previous folder. Disable photo
  actions that cannot succeed. If a file disappears after selection, show the path and let the user pick another image.
- Show refresh progress and recovery below the preview. Keep the last check time in the tray tooltip.
  With no history, show **Getting your first wallpapers…**.
  If offline, keep saved photos available, show the last attempt and **Retry**. If the folder is unavailable, show its
  path and **Choose folder…**. Show brief toasts for a successful manual check and **Wallpaper set**.
  Announce user-requested results to assistive technology. Routine timer passes should stay quiet.

## Plan 3 · Simplify settings, slideshow setup, and maintenance

| Section | Proposed interaction |
| --- | --- |
| Wallpaper folder | Show a selectable **Wallpaper folder** path with **Browse…** and **Copy path**. Use the Windows folder picker. Accept a pasted absolute path or a supported environment-variable path. Explain where the app saves new wallpapers and where older files stay. Keep **Open wallpapers folder** in the tray. |
| Windows slideshow | Make **Open Windows Background settings** the main action. Save edits before the handoff. Tell the user to select **Slideshow** and choose the displayed folder. If Windows cannot open the page, show the manual navigation path. |
| Startup | Use one self-labeled checkbox, **Start BingWallpaper when I sign in**. Explain that downloads continue in the tray. Recommend opt-in for fresh installs and preserve existing users' saved choices, including the previous default for upgrades. |
| Save and cancel | Replace **Close** with **Cancel**. Put Save and Cancel together. Enter saves valid edits and Escape cancels. Put invalid-path feedback next to the field and focus it. Preserve the draft on failure. If Windows rejects the startup change after JSON is written, say exactly which change needs a retry. |
| App information | Keep update and uninstall commands in the installed app’s tray menu. Provide a place to find the app version. Distinguish “Up to date” from an unavailable feed or a newer release without an installable asset. Confirm download and restart, show progress, and offer retry on failure. |

Use a content-sized, resizable **Wallpaper setup** dialog. Link each visible label to its input and expose
checkbox state. Opening it again from the tray restores its draft. The gallery's **Choose folder…** action
focuses the folder field. Use system text, brushes, and accent resources. Match the user's Windows date format
in the UI and keep existing date-based filenames compatible. Verify tray appearance separately from WPF.
[WPF accessibility practices](https://learn.microsoft.com/en-us/dotnet/framework/ui-automation/accessibility-best-practices)
and [Windows Background settings URI](https://learn.microsoft.com/en-us/windows/apps/develop/launch/launch-settings#personalization).

When startup cannot read the settings file, show its path and offer **Open settings folder**, **Retry**, and **Exit**.
Keep the original file available for repair. For a first installation, state the per-user scope and the sign-in choice
before installation completes. Show a short route to the gallery, folder, and slideshow on first use.

## Release checks

| Journey | Acceptance check |
| --- | --- |
| First use and offline return | Test a fresh offline profile and an existing offline library. The window explains its state. Retry succeeds after reconnection. A timer tick during retry starts one pass. Cached photos remain usable. |
| Find and apply | Seed at least 31 photos with a first page of ten. Reach the oldest using only the keyboard. Refresh between page loads. Verify each row appears once and selection stays put. Apply a valid image, then test a missing file. Each outcome is visible and announced. |
| Layout and access | Test a snapped window, a maximized window, 100%, 150%, and 200% display scaling, enlarged system text, a long title, a long credit, and a long folder path. Use Tab, arrows, Enter, and Escape. In Narrator, hear each field name, row title and date, selection, and result. Test light, dark, and a Windows contrast theme, including the tray menu. |
| Close and reopen | Test X, Hide to tray, minimize, Start, tray left-click, and keyboard invocation from tray overflow. Restore the same selection and Settings draft. Exit ends the process. A sign-in launch stays in the tray and an explicit launch opens the window. |
| Settings and slideshow | Test picker confirmation and cancellation, manual entry, an inaccessible folder, and a rejected startup change. Start with malformed JSON, repair it, and retry. Confirm the next download goes to the new folder, older previews still work, and Windows can use the copied folder for a slideshow. |
| Update and uninstall | Test source and installed builds, no update, unavailable asset, offline check, declined restart, and successful update. Test uninstall from the tray and Installed apps, including cancellation, active refresh, helper launch failure, reinstall, and retained files. |

Run the existing [smoke checks](smoke-checks.md) alongside these scenarios. For the first prototype, ask users to
find an older picture, recover the hidden app, and find uninstall without coaching. Record the first command they
try and any point where they stop. Usage frequency is unknown. The proposed removals address duplication, misleading
labels, or a task that has a simpler replacement.

The prototype fixture exercised WPF controls and simulated system theme resources. Gallery results for Narrator,
display scaling, and the desktop wallpaper are recorded in [T-023](../TASKS.md#t-023-make-the-photo-library-resizable-and-accessible).
The [project backlog](../TASKS.md#open) tracks the remaining tray, sign-in, update, and removal checks.
