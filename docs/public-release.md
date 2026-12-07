# Dayward Gallery public release review

Reviewed on 6 December 2026.

## Name and icon

Use **Dayward Gallery** and the purple landscape and amber sun icon in
[`src/logo.ico`](../src/logo.ico). The app saves Bing wallpapers and displays photos from the
folder the user chooses.

| Surface | Name and icon |
| --- | --- |
| File Explorer | The executable shows the landscape icon. **Properties > Details** shows **Dayward Gallery** as the product and file description and **Ali Torabi** as the company. |
| Windows Installed apps and Start | Registration uses **Dayward Gallery** and the executable icon. |
| GitHub Releases | The release workflow uses the title **Dayward Gallery vX.Y.Z** and the asset name **DaywardGallery.exe**. |

The name was checked with a web search. Trademark clearance in the intended release markets is
still pending.

## Windows runtime

The self-contained Windows x64 build includes .NET and Windows Desktop files under several
licenses. Microsoft's Windows component list identifies the single-file runtime, `coreclr.dll`,
the native symbol reader `Microsoft.DiaSymReader.Native.amd64.dll`, and the WPF native libraries
`PresentationNative_cor3.dll`, `vcruntime140_cor3.dll`, and `wpfgfx_cor3.dll` under the .NET
Library License. It lists WPF's `D3DCompiler_47_cor3.dll`
under the Windows SDK license. The other files in that list use MIT.
[.NET Windows component list][runtime-files] · [.NET Library License][runtime-terms] ·
[Windows SDK license][sdk-terms] · [Windows SDK redistribution list][sdk-redist]

The Microsoft licenses allow distribution of covered object code as part of the application
subject to their terms. They require protective terms that distributors and external users agree
to, and contain indemnity and trademark conditions. The Windows SDK terms also require a valid
copyright notice and preservation of the original component notices. The current About window
makes notices available for reading. A self-contained public build needs an agreement that covers
these requirements, including how users accept it before installing and how distributors agree.
Keep the app's MIT license and all applicable component notices available for the exact published
versions. Verify the notices and the agreement against each runtime update.
[.NET Library License][runtime-terms] · [Windows SDK license][sdk-terms]

If the publisher chooses to avoid bundling the runtime, assess a framework-dependent installer
that requires Microsoft's .NET Desktop Runtime. Audit its output for any other redistributable
files and verify the prerequisite on a clean Windows profile.

## Windows installer verification

GitHub releases use unsigned Windows installers. The release workflow checks the executable
metadata, asset size, and SHA-256 digest.
[Release verification steps](development.md#verify-the-release)

[runtime-files]: https://github.com/dotnet/core/blob/main/license-information-windows.md
[runtime-terms]: https://dotnet.microsoft.com/en-us/dotnet_library_license.htm
[sdk-terms]: https://learn.microsoft.com/en-us/legal/windows-sdk/license
[sdk-redist]: https://learn.microsoft.com/en-us/legal/windows-sdk/redist
