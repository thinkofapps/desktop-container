# Desktop Container (Portable)

A lightweight, portable Windows-native desktop organizer. It places translucent, resizable, titled containers inside the Windows desktop (`Progman`) behind all application windows, rearranging Windows' native desktop icons directly via official Windows Shell COM interfaces (`IFolderView` / `IShellItem`) without drawing replacement icons, injecting memory into `explorer.exe`, or installing global input hooks.

## Features
- **Native, Clean & Portable**: Single 64-bit executable (`bin\DesktopContainer.exe`) built with official Windows Shell COM (`IFolderView`, `IShellItem`, `IDesktopWallpaper`) and standard `.NET Framework 4.8` APIs — zero cross-process memory APIs (`VirtualAllocEx` / `WriteProcessMemory`), zero global mouse/keyboard hooks (`SetWindowsHookEx`), and zero external dependencies. Stores all container layouts and icon positions in `containers.json` next to the executable.
- **Exact Desktop Wallpaper Click-Through Overlay (Themes, Custom Colors, Global Opacity & Smooth Hover-Reveal)**: Choose from 6 built-in named color themes or select **Custom** in **Settings** to pick your own **Title Bar**, **Border**, and **Background** colors with live desktop preview (including automatic light/dark title bar text contrast). Each container's interior overlay (`WS_EX_LAYERED | WS_EX_TRANSPARENT`) paints the **exact slice of your Windows desktop wallpaper** behind that container while the back frame stays hollow. Global **Overlay Opacity** (`0%–100%`, shared by all containers) smoothly fades or completely hides the container **title, border, and icons** together into your real desktop wallpaper, and global **Hide Background Overlay on Hover** smoothly transitions title, border, and icons to full visibility when hovering over a container.
- **Native Desktop Icons, Icon Size Selector, Proportional Compact Gaps, Scrollable Hiding & Auto-Expand Option**: Drag any Windows desktop icon into or out of a container; auto-arrange and desktop snap-to-grid are automatically turned off for pixel-exact placement. Switch desktop icon sizes (`Extra Small 24 px`, `Small 32 px`, `Compact 40 px`, `Medium 48 px`, `Large 64 px`, `Extra Large 96 px`, or `Keep Current Windows Size`) and fine-tune **Icon gap** (`60%–160%`) directly in **Settings**: horizontal/vertical cell gaps, container edge padding, and `SysListView32` label boxes (`LVM_SETICONSPACING`) automatically scale proportionally with icon size and reposition all icons immediately. By default, overflowing rows are hidden off-screen and scrolled via the **mouse wheel** or **scrollbar** (and automatically restored on exit); you can also toggle **Auto-Expand Containers (Instead of Scrolling)** in **Settings**.
- **Fallback Container**: Mark any container with the `★` button (or right-click menu -> `Mark as Fallback Container`) to automatically route newly created desktop icons into it.
- **Start on Windows Sign-in**: Enable **Start Desktop Container when I sign in to Windows** in **Settings** to launch the app automatically for the current Windows user.
- **Move, Resize, Snap & Non-Overlap**: Drag title bars to move containers (icons move with them) and drag any edge/corner to resize. Containers snap magnetically to neighbors and desktop edges (and to a configurable pixel step, default `10 px`, adjustable in **Settings**), cannot be dragged outside the desktop, and never overlap (enforcing a `5 px` minimum gap between containers). Double-click a title bar to rename, click `⋯` / right-click a title bar for container actions (`Rename`, `Mark as Fallback`, `Create/Draw Container`, `Delete`), and open **Settings** from the system tray icon to configure all global appearance and layout options with live desktop preview.

## Build & Run
Run `build.bat` (or `powershell -ExecutionPolicy Bypass -File build.ps1`) to compile `bin\DesktopContainer.exe` using the built-in Windows C# compiler (`csc.exe`).
Launch `bin\DesktopContainer.exe` directly — no installation required. Control global options from the **Desktop Container** system tray icon.

## License
Released under the **MIT License** — see [LICENSE](LICENSE).

- **Author**: Carsten Wilhelm — `support@thinkofapps.de`
- **Copyright**: Copyright (c) 2026 Carsten Wilhelm - support@thinkofapps.de

*Disclaimer: Independent open-source project; not affiliated with or endorsed by Stardock.*
