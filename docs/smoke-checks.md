# Manual smoke checks

Run the [automated tests](development.md#automated-tests), then build and run the app using
the [development guide](development.md). Use a test Windows profile to isolate startup registry
and wallpaper changes.

- First launch. Run from source. Confirm that the gallery and tray show **BingWallpaper Dev**,
  the app creates `%LOCALAPPDATA%\BingWallpaper.Dev\BingWallpaper.db`, and the default wallpaper
  folder is `%USERPROFILE%\Pictures\BingWallpaper Dev`.
- Repeat launch. Keep the source build in the tray and start it again. Check that the second
  process exits quietly, one tray icon remains, and that icon reopens the existing gallery.
  Exit from the tray and launch again. Check that history loads without duplicate entries.
- Side by side. Keep the installed app running and launch from source. Verify one gallery and
  tray icon for each app. Launch the installed app again from Start and check that its second
  process exits quietly. Save a folder change in Dev and verify that settings, history, and logs
  use the development profile. Check that the installed app's sign-in entry and settings keep
  their prior values. Confirm that Dev Wallpaper setup hides the sign-in option.
- Windows sign-in. Enable startup in Wallpaper setup in the installed app. Sign out and sign in
  with a wallpaper due.
  Check that the tray icon appears, the gallery stays hidden, and the JPEG downloads.
  Click the tray icon to open the gallery. Exit from the tray, then launch from Start and
  check that the gallery opens immediately.
- Failed wallpaper download. Start with a fresh test database and make Bing unavailable. Wait for
  the download error in the main window, then exit from the tray menu. In today's `BingWallpaper-*.jsonl`
  file under `Logs`, confirm that one `Error` record gives the failed step and cause. If Bing supplied
  a valid publication date before the failure, confirm that the record includes that date.
  Check for the `BingWallpaper.Wallpapers.BingDownloaderService` category and an exception. If Bing
  returned an HTTP error, check the numeric `http.response.status_code` attribute. For an installed
  run, find the log in `%LOCALAPPDATA%\BingWallpaper\Logs`. Restart the app while Bing is still
  unavailable, then restore the connection while the app runs. Check that the app retries within
  five minutes of the failed pass and the missing wallpaper appears once in the history.
- Unavailable archive image. Start with history two days behind. Serve both recent entries in
  one archive response. Return 404 for yesterday's JPEG and serve today's JPEG. Check that the
  same refresh saves today's JPEG as `yyyyMMdd.jpg` using Bing's publication date and shows one
  history entry for it.
  Check the log for one 404 for yesterday. Let another refresh run and confirm there is still one
  JPEG and one history entry for today.
- Wallpaper setup. Save settings and confirm `appsettings.json` in the active app data folder
  contains the new values. Relaunch the app and confirm the values persist. Select an image and
  check that the preview and wallpaper command use it.
- Settings save failures. Keep a copy of the valid file in the test profile. With Wallpaper setup open,
  make the file invalid JSON and select **Save**. Restore the valid file, open it for reading with
  `System.IO.FileShare.Read`, and select **Save** again while the stream stays open. For each
  failure, check that Wallpaper setup shows an error, stays open with the edits, and keeps the file and
  active settings intact. Close the stream and save again. Check that the edits take effect,
  including the Windows startup choice for the installed app, and that the dialog closes.
- Unavailable wallpaper folder. In a test profile with a wallpaper due for download, close the
  app and set `ApplicationSettings.BasePath` in `appsettings.json` to a folder on a disconnected
  drive or to the path of an existing file. Start the app. Check that the main window opens and
  shows the configured path. Select **Choose folder…** and check that **Wallpaper folder** has
  keyboard focus. Try to save the unavailable path. Check that the dialog shows an error, keeps the
  edits, and leaves the settings file intact. Save a usable folder. Within five minutes, check that the new JPEG
  appears in that folder and the main window shows one history entry for it. Repeat the startup
  check with the unavailable path. Check that saved photos and the tray **Wallpaper setup…** command
  remain available.
- Database upgrade. In a development test profile without a settings file, place a copy of an
  existing `BingWallpaper.db` in `%LOCALAPPDATA%\BingWallpaper.Dev`. Use a database with a test
  wallpaper folder. Verify the app imports the saved settings into JSON and preserves image
  history. Save a different value and restart to verify the app uses the JSON value.

## Photo library

1. Use a test library with at least 31 photos, including two with the same date, and a first page
   of 10. Use Tab and the arrow keys to select a photo. Load older wallpapers three times while a
   refresh adds a new photo. Check that the selection stays in place and every photo appears
   once, newest date and ID first. Repeat with an old or invalid `InitialLoadingImageCount` setting.
2. Select a photo with a long title and credit. Snap the window and maximize it at 100%, 150%,
   and 200% display scaling and with enlarged system text. Check that the title wraps, the preview
   keeps its aspect ratio, and the buttons fit. Scroll to the end of the credit and copy its last
   line. Confirm the list keeps its selection, scroll position, and focus as the layout changes.
3. Use Narrator and the keyboard to move through the gallery. Check the list name, full date and
   title of each row, selection, and action names. In the test profile, change the Windows short
   date, long date, and short time formats, then restart the app. Check the date in the list and
   caption, the date Narrator reads for the row, and the refresh time in the tray tooltip.
   Check that the **Set as wallpaper** label has no underscore. Press **Alt+S** to apply a valid
   image. Check the desktop and the **Wallpaper set** toast. Confirm that it disappears
   automatically, the keyboard focus stays in place, and Narrator announces the result once.
4. With a photo selected, rename its JPEG in File Explorer. Check that the gallery shows its path
   and disables **Set as wallpaper** and **Show in folder**. Restore the file. Check that **Show
   in folder** selects it in its original folder, including after changing **Wallpaper folder**. Check
   that **Open image on Bing** opens the selected photo and remains available if its JPEG is missing.
5. Select a photo downloaded with a valid HTTPS Bing search link. Check that **Learn about this
   photo** opens the search results and **Open image on Bing** opens the image. Select a photo
   with an invalid search link, then a photo saved before search links were added. In both cases,
   check that **Learn about this photo** disappears and **Open image on Bing** remains available.
6. Make Bing unavailable, then run a refresh with and without saved photos. Check that the gallery
   shows the last attempt and **Retry** and that saved photos are usable. Reconnect and retry.
   Check for a brief **Wallpapers checked** toast. Confirm that the footer closes, the gallery
   uses the space again, and the tray tooltip shows the last check time. Verify that scheduled
   checks close the footer after success and show no toast.

## Wallpaper setup and slideshow

1. Choose **Wallpaper setup…** from the tray. Use Tab to move through the folder field, buttons,
   and sign-in checkbox in the installed app. Check the names with Narrator.
2. Select **Browse…** with the keyboard. Cancel the picker and check that the path stays the same.
   Open the picker again and choose a test folder. Select **Copy path** and paste it into a text
   editor. Check that the copied path matches the test folder. Press Escape, reopen the dialog,
   and check that the saved folder is still active.
   If the picker fails to open, check that the error appears below the folder field. Confirm
   that the draft path stays in place and that you can edit it or try **Browse…** again.
3. Paste a full path for a different test folder. Check that **Open Windows Background settings**
   has no underscore. Press **Alt+O** and check that the app saves the path and opens
   **Personalization > Background**. Select
   **Slideshow** and choose the test folder. Confirm that Windows uses images from that folder.
   Return to Wallpaper setup and check that **Copy path** copies the newly saved path.
4. With test settings in use, enter a relative path and select **Save**. Check that the dialog
   reports the error and returns focus to the folder field. Enter a usable path and press Enter.
   Check that the dialog closes. Reopen it and confirm the saved path.
5. In a fresh test profile, check that **Prefer UHD** is selected. Refresh with a feed entry
   that offers UHD. Check that the downloaded JPEG is 3840 × 2160. Refresh again and confirm
   that the gallery lists the photo once. Use the keyboard to clear **Prefer UHD**, save, and
   reopen Wallpaper setup. Check that it stays clear and the saved file stays intact.
   Select **Prefer UHD** again and save. With a new feed entry, simulate a UHD request or
   decode failure and check that the gallery shows the standard JPEG once.
6. On a vertical Windows display, apply a UHD image with **Set as wallpaper**. Check which parts
   of the photo Windows crops. Compare with Bing's portrait JPEG for the same photo.
7. With a saved U.S. photo from today, select Japan in Windows **Language & region**. Refresh
   and check that the gallery shows `ja-JP` and the new wallpaper. Confirm that each entry has its
   own JPEG and the earlier photo still opens. Refresh again and confirm that each photo appears once.
8. In Windows **Language & region**, choose Canada and put French first in **Preferred
   languages**. Refresh and check for `fr-CA`. Put English first and refresh. Check for `en-CA`.
   Repeat with a test settings file that still contains `WallpaperRegion` set to `ja-JP`. The
   gallery should follow Windows. Save a folder change and confirm that the old key is removed.
9. Choose Hungary and refresh. If Bing returns `ROW`, check that the gallery shows **Global**.
   Make Bing unavailable, select a country that the app has not checked, and refresh. Check that
   the gallery reports a refresh error, saved photos open, and Retry works when Bing is available.
   Restore the original Windows preferences after the checks.

## System tray

1. Start BingWallpaper and find its icon in the system tray or the hidden icon menu. Select a
   saved wallpaper. Use **Hide to tray** in the tray menu, then select **Open BingWallpaper** from the
   icon menu. Check that the same wallpaper is selected and the window comes to the front.
   Repeat with the title bar **X** and by clicking the icon. Minimize the window, then reopen it
   from the tray. Check that there is still one icon and the window returns to its normal size.
2. With the main window hidden, select **Wallpaper setup…** from the tray. Edit a value without
   saving, minimize the dialog, and select **Wallpaper setup…** again. Check that the same window
   and edit return. Reopen the gallery and repeat. Close the dialog, reopen it, and confirm the
   unsaved edit is gone.
3. Use **Open wallpapers folder** and check that File Explorer opens the configured folder.
   With a temporary wallpaper folder, rename it while BingWallpaper runs, then select the
   action again with the gallery hidden. Check that a Windows tray notification points to
   **Wallpaper setup** and that BingWallpaper stays running without opening a dialog.
4. On Windows 11, open **Settings > Personalization > Taskbar > Other system tray icons**. Turn
   on **BingWallpaper** and check that its icon moves out of the hidden icon menu. With both
   BingWallpaper windows open, select **Exit BingWallpaper**. Check that the process ends and the icon is gone.
   Start the same executable again and check that the icon is still visible on the taskbar.
5. In a Windows test profile, hide the main window and sign out. Verify sign-out completes
   without a prompt from BingWallpaper. In the installed app, accept an update and hide the main
   window during the download. Check that the old process exits and the new version starts with
   one tray icon.
6. Leave the app in the tray across a date change. After Bing publishes its next image, check that
   the slideshow folder receives one new date-named JPEG and the reopened window shows one history
   entry for it. Keep the app running for another check and confirm that the image stays listed once.
7. Press **Win+B**, select the tray icon, and open its menu with **Shift+F10**. Use the arrow
   keys to reach each command and Escape to dismiss the menu. In the gallery, press **Alt+R**
   during a slow refresh, then choose **Refresh wallpapers** from the tray. Verify one download
   pass, the status in the tray tooltip, and the same selection. Hide the gallery and repeat
   the manual refresh. Check for one Windows tray notification. Suppress banners in Windows and
   confirm that the result is still in the tray tooltip and gallery. Confirm that scheduled
   refreshes, including failed attempts, show no tray notification. In a source build, verify
   that the tray menu omits **Manage app**.

## Windows appearance

- Open **About BingWallpaper…** from the tray, including while the gallery is hidden. Compare the
  version with the executable's **Properties > Details**. With the network disconnected, use the
  keyboard to switch between **App license** and **Third-party notices**. Check that you can read,
  scroll, and copy the text in either tab. Press Escape and reopen About from the tray.

1. In Windows Settings, go to **Personalization > Colors**. Set the app mode to **Light** and
   choose a manual accent color. Open BingWallpaper and then open Wallpaper setup. Check the surfaces
   and text in both windows.
2. With both windows open, change the app mode to **Dark** and check that both windows update.
   Choose a different accent and check both windows again. Switch back to **Light**. Start the app
   in **Dark** mode and confirm that both windows open with dark surfaces and readable text.
3. In each mode with each accent, use **Tab** to move through the Wallpaper setup controls.
   Use the arrow keys to select a wallpaper. Check that the selected image, keyboard focus,
   checkbox, text fields, **Set as wallpaper**, and **Save** are easy to see.
4. With both windows open, go to **Accessibility > Contrast themes** in Windows Settings and
   apply a contrast theme. Check text, keyboard focus, and the wallpaper selection. Select a
   different wallpaper, then change and save a setting. Reopen Wallpaper setup and confirm the saved
   value. Turn off the contrast theme and check that both windows use the regular colors again.

## Installed app

- First install. In a standard Windows user profile, run `BingWallpaper.exe` from Downloads
  and cancel. Confirm it leaves the app uninstalled. Run it again and confirm. Check that the app
  opens without elevation, appears in Start and Installed apps, and writes its database to
  `%LOCALAPPDATA%\BingWallpaper`. If startup is enabled, verify that it runs the installed
  executable when you sign in.
- Legacy install. Close an older Inno Setup installation with image history. Install the new version and verify that it
  shows the old history. If the per-user settings file was absent, check that it imports legacy settings. Confirm the
  old database is still present.
- Manual upgrade. Exit the installed app from its tray menu and run a higher-version executable
  from Downloads. Confirm the new version opens at the same install path with its Start
  shortcut, startup choice, settings, image history, and wallpapers. Run an older download and
  confirm the installed version stays in use.
- In-app update. Start an older built-in installation with a newer stable release available.
  Select **Manage app > Check for app updates** and decline. Check that the version and running app stay the same.
  Check again and accept. Confirm the app restarts at the newer version. Check the same path,
  registration, and user data as for the manual upgrade. Confirm the install folder has no
  `BingWallpaper-update.exe`, `BingWallpaper.pending`, or `BingWallpaper.previous`. Check once
  more with the gallery hidden and confirm that a Windows tray notification reports no
  installable update. Verify that an update with an installable release still asks before
  downloading and restarting.
- Failed download. Interrupt the connection after an update begins downloading. With a test HTTP
  response, also return an asset with an incorrect size, digest, or file version. Confirm each
  failure reports an error without an OK prompt, keeps the old app running, and allows a retry
  with a valid asset.
- Failed replacement. In PowerShell, open the installed executable for reading with
  `System.IO.FileShare.Read` and keep that stream open. Accept the update. Confirm the helper
  reports a replacement error and the installed file still has its original version. Close the
  stream, reopen BingWallpaper, and confirm the update succeeds on retry.
- Uninstall. Use a disposable Windows profile. Enable sign-in startup, save a custom wallpaper
  folder, and record a JPEG and its history entry. With an unsaved Wallpaper setup edit, choose
  **Manage app > Uninstall BingWallpaper…** from the tray. Press Escape, then repeat and select
  **Return to Wallpaper setup**.
  Verify that the edit is still there. Repeat from the tray with the main window hidden.
- Accept uninstall from the tray during a wallpaper refresh. Verify that the app exits
  and Windows removes the executable, maintenance helper, Start shortcut, Installed apps entry,
  and matching startup entry. Reinstall and verify the saved settings, history entry, and JPEG.
  Repeat through Windows Installed apps after **Exit BingWallpaper**.
- To test a helper launch failure, create a directory named `BingWallpaper-maintenance.exe` in
  the disposable install folder. Confirm uninstall and check that the error allows retry and tray
  refresh works. Remove the empty test directory and repeat uninstall. During an app update,
  confirm the tray menu disables uninstall and Exit until the update completes or fails.
