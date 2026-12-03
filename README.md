<!-- PROJECT LOGO -->
<div align="center">
  <a href="https://github.com/torabi-ali/BingWallpaper">
    <img src="src/logo.ico" alt="Logo" width="80" height="80">
  </a>

  <h3 align="center">Bing Wallpaper</h3>

  <p align="center">
    Download Bing image everyday!
    <br />
    <a href="docs/development.md"><strong>Explore the docs »</strong></a>
    <br />
    <br />
    <a href="https://github.com/torabi-ali/BingWallpaper/releases/latest">Download</a>
    ·
    <a href="https://github.com/torabi-ali/BingWallpaper/issues">Report Bug</a>
    ·
    <a href="https://github.com/torabi-ali/BingWallpaper/issues">Request Feature</a>
  </p>
</div>



<!-- ABOUT THE PROJECT -->
## About Bing Wallpaper

This project is a long-standing hobby of mine. It automatically downloads the Bing image of the day and saves it in a folder that you can use to create a slideshow for your Windows theme settings. After a short period, you will have an amazing wallpaper slideshow that never bores you.



### Built With

The project originally was written by .NET Framework. I tried to migrate to .NET 8 as a playground and have some fun with it which turned out supoer fun.


* MVVM Architecture
* .NET 9
* SQLite
* MaterialUI
* NLog
* Inno Setup

## Repository layout

- `src/` contains the WPF app. `Wallpapers/` and `Settings/` each contain their windows, view models, and services.
- `installer/` contains the Inno Setup script.
- `docs/` contains the [development guide](docs/development.md) and [manual smoke checks](docs/smoke-checks.md).


<!-- LICENSE -->
## License

This project is licensed under the [MIT License](LICENSE.txt). Feel free to use, modify, and distribute this codebase according to the terms and conditions of the license.
