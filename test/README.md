# Manual smoke checks

The repository has no automated test project. Build and run the app using the [development guide](../doc/development.md). Use a test Windows profile to isolate startup registry and wallpaper changes.

- First launch. Confirm the app creates a database next to the executable, downloads images to the configured folder, and shows the images in the main window.
- Repeat launch. Confirm existing images are visible and the app does not add duplicate entries. When changing downloads or retries, also check an interrupted or failed download.
- Settings and UI. Save settings, relaunch, and confirm the values persist. Select an image and check that the preview and wallpaper command use it.
- Database upgrade. Place a copy of an existing `BingWallpaper.db` beside the executable and confirm the app opens it and preserves settings and image history.
