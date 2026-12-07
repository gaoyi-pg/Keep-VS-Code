# Keep VS Code

[简体中文](README.zh-CN.md)

Click the VS Code window's **×** button to minimize it to the Windows taskbar and keep the editor running. Click the taskbar icon to restore the window.

Keep VS Code is a Windows desktop extension with a small bundled .NET component. The extension starts the component automatically and provides an explicit quit command.

## Install

1. Download the latest **win32-x64.vsix** from [Releases](https://github.com/gaoyi-pg/Keep-VS-Code/releases).
2. In VS Code, open Extensions, select the **…** menu, and choose **Install from VSIX…**.
3. Select the downloaded package. If VS Code requests a window reload, complete it.

You can also run this command in PowerShell from the download directory.

```powershell
code --install-extension .\keep-vscode-1.0.0-win32-x64.vsix
```

The initial release targets Windows x64 and Microsoft Visual Studio Code Stable 1.100 or later. Desktop integration was tested on Windows 11 25H2 with VS Code 1.149.0.

## Use

| Action | Result |
| --- | --- |
| Click the window's × button | Minimize the window to the taskbar. |
| Click its taskbar icon | Restore the window. |
| Run **Keep VS Code: Quit VS Code** from the Command Palette | Ask for confirmation, then request a normal VS Code quit. |
| Run **Keep VS Code: Disable close to taskbar** | Stop the Windows component and restore ordinary close-button behavior. |
| Run **Keep VS Code: Enable close to taskbar** | Start or restart the Windows component. |

The system-tray icon also offers **Open VS Code** and **Quit VS Code**. Multiple editor windows share one component. Each extension host registers its lifetime, and the component stops after its registered hosts have ended.

This release handles mouse clicks on the window's × button. **Alt+F4** and the **File > Exit** menu retain their VS Code actions.

## Settings and troubleshooting

```json
{
    "closeToTaskbar.enabled": true,
    "keepVSCode.logDirectory": ""
}
```

The log directory defaults to VS Code's extension storage. An absolute custom path can be supplied with keepVSCode.logDirectory, followed by a window reload. Component events are written to native.log.

If the close button stops minimizing the window, run **Keep VS Code: Enable close to taskbar**. The same command also retries component startup. Startup failures appear in the **Keep VS Code** output channel.

The companion checks the clicked window's executable path and the Windows close-button hit-test result. It uses a per-user, per-installation singleton and releases its mouse hook when it stops.

## Build from source

On Windows, install Python 3.9 or later and Node.js 18 or later. The build uses the .NET Framework C# compiler included with this Windows installation.

```powershell
python scripts/build.py
```

The build runs the extension's tests, checks JavaScript syntax, compiles the Windows component, and creates the VSIX under dist/. The package contains the extension runtime and compiled companion.

Source files are in src/extension.js and native/KeepVSCode.cs. The extension's original identifier, gaoyi-local.close-to-taskbar, is retained so the first prototype upgrades in place.
