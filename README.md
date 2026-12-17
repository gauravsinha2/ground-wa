# WhatsApp Backup for Windows

A portable Windows utility for manually copying accessible WhatsApp Messenger and WhatsApp Business backup files and media from an Android phone over USB. The app is built with C# and Windows Forms on .NET Framework 4.8. It does not install a service or require a companion Android app.

## Download and run

1. Download the project as a ZIP from GitHub using **Code > Download ZIP**, or use the executable in the [`release`](release) folder.
2. If you downloaded the project ZIP, extract it. If you use the release folder, copy that folder somewhere convenient.
3. Run `WhatsAppBackup.exe` as a normal Windows user. No installer is required.
4. Install or locate the official Android SDK Platform Tools. In the app's **Settings**, select `adb.exe` if it is not found automatically. The app looks for an explicitly selected path, then an `adb` folder beside the executable, then `adb.exe` on `PATH`.
5. Unlock the phone, enable USB debugging, connect it with a data-capable USB cable, and authorize only a computer you trust. On the **Backup** tab, refresh and review the selected device, WhatsApp installation, detected files, and current database timestamp before starting.

The first run may require the phone to be unlocked and USB debugging authorization to be accepted. ADB can start its local server and create authorization keys in your Windows profile. The app does not read live chat databases, decrypt chat data, or modify phone files.

## Build from source

### Requirements

- Windows 10 or 11
- Windows PowerShell 5.1
- .NET Framework 4.8 or later
- The .NET Framework C# compiler, included with the .NET Framework installation

No NuGet restore or third-party build package is needed. From the repository directory, open PowerShell and run:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

The executable is written to `bin\Release\WhatsAppBackup.exe`. Run it with:

```powershell
.\bin\Release\WhatsAppBackup.exe
```

To compile and run the synthetic test suite:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -Test
```

Tests use synthetic files and fake ADB transport fixtures; they do not require a phone or personal backup. To create a portable ZIP after building and testing:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\package.ps1
```

The package script places the portable folder and ZIP in `dist\WhatsAppBackup` and `dist\WhatsAppBackup.zip`. The ZIP contains the executable, `README.txt`, and `LICENSE.txt`.

## What it copies

The app copies only files accessible through Android's USB debugging interface. Depending on the installation and selections, this can include current and historical encrypted databases, media, and backup files. It preserves copied data as ordinary files; it does not decrypt or display chats. Some Android profiles, cloned apps, private spaces, and scoped-storage locations may be inaccessible.

Choose a dedicated destination with enough free space. The archive is cumulative: files removed from the phone are not automatically deleted from the PC. Media in the archive may be readable by anyone with access to the destination drive, so protect it appropriately. Keep the original phone and any recovery information safe; a successful copy alone does not prove that a backup can be restored.

See [`README.txt`](README.txt) for operating details, archive layout, verification levels, resume guidance, and troubleshooting. See [`LICENSE.txt`](LICENSE.txt) for license terms.
