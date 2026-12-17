WhatsApp Backup for Windows
USB backup of accessible WhatsApp Messenger and Business files

First run
---------
1. Extract the whole ZIP. Use Windows 10 or 11 with .NET Framework 4.8,
   working USB drivers and a trusted copy of Android SDK Platform Tools.
   Launch WhatsAppBackup.exe as a normal user. No installation is needed.
2. In Settings select your existing official adb.exe and save settings.
   Alternatively put the official tools together in an adb folder beside
   the app, including adb.exe, AdbWinApi.dll and AdbWinUsbApi.dll. The last
   search location is PATH. A missing override must be fixed or cleared.
   Refresh on Backup to see the resolved path and version in Settings.
3. Enable USB debugging on the unlocked phone. Connect a data cable and
   authorize only a trusted computer. ADB may start its own local server
   and create authorization keys in your Windows profile. The app leaves
   shared ADB sessions alone. Disable debugging afterward if appropriate.
4. Select Refresh. Check the device identifier, installation, account,
   Android and WhatsApp versions, root and current database time. Multiple
   phones or roots require a choice. Only the chosen root is included.
   A local database may omit newer messages. If missing, older than 24
   hours or unexpected, check both clocks, complete a fresh backup inside
   WhatsApp, then refresh and confirm that the local timestamp changed.
   Times display in PC local time. A manual action may leave the file
   unchanged. Missing or empty current databases block a current copy.
   Uncheck Current for a clearly limited selection, such as Media alone
   or Historical alone. Unknown formats are retained as opaque files.
5. Browse to a dedicated local folder on a protected NTFS or exFAT drive.
   Use a short path. Leave space for history, metadata and filesystem
   allocation in addition to the 67.11 MB reserve (64 MiB). FAT32 cannot
   store a file of 4 GiB or larger. Save settings to keep the destination.
   Same-drive paths are saved relative to the application. If the volume
   changes, confirm the drive by browsing to the intended folder again.
   Unwritable settings stay in memory for this session.
6. Keep all four selections for the broadest accessible copy. Historical
   includes database companions. Media and Backups include nested and
   hidden files. Unselected components, other top-level folders, private
   data, cloud-only media and inaccessible profiles remain outside the copy.
   Review the component counts and warnings. Start Backup calculates the
   transfer plan first. Check the confirmation, then approve the copy.
   Keep both drives connected. Avoid using WhatsApp during the run.
   The confirmed list defines this copy. New Media or Backups files that
   arrive after Refresh are left for the next run. Check the pending counts
   in History, refresh again and start another copy to include new arrivals.
   Resume can review a changed database set after an interruption.
7. Check the final status, scope, counts and verification. Refresh History
   for run details and offline checks. Open Folder to inspect a few media
   files. A repeat run should skip unchanged content. Keep the original
   phone and your recovery information separately. Never erase or reset a
   phone solely on the strength of a copy.

Keeping the laptop awake
------------------------
The app requests protection from automatic idle sleep during storage scans,
backup planning, copying, resume and verification. The status beside the
Activity log button shows when protection is active. The app releases its
request when each operation finishes, fails or is canceled. No Windows
power plan changes or administrator privileges are needed. Normal sleep
settings apply when idle or waiting for you to confirm a copy.

The display can turn off. Keep the lid open and the charger connected.
Manual sleep, closing the lid, low battery or system policy may still
suspend the laptop. If Windows declines the request the app warns you.
This feature cannot keep a USB cable or ADB session connected.

Reading progress
----------------
Sizes and speeds use decimal KB, MB, GB and TB. For example, 1 GB is
1,000 MB. The manifest retains exact byte counts. Elapsed time includes
preparation. The remaining time estimates copying only. Final checks and
publication may take additional time. History shows local dates and times.

The app uses the Android base64 tool with the -w option to protect binary
files from line-ending changes by Windows ADB. It decodes the stream as it
arrives. Disk files remain ordinary binary files. This adds about a third
to the USB data volume. Progress counts decoded file data.

What verification means
-----------------------
Basic checks presence and byte count. Local database SHA-256 hashes also
support deduplication. Standard adds phone versus PC database SHA-256.
Full compares phone and PC SHA-256 for all selected files, even skips.
No silent fallback occurs if the phone lacks sha256sum. Choose a different
mode explicitly only if you accept its limitations. Offline verification
checks stored hashes where available and sizes for the rest. It cannot
compare to the phone. No mode decrypts chats or proves WhatsApp can restore.

Incremental matching uses relative path, source size and modification time
in seconds, local metadata and available evidence. Basic and Standard can
miss same-size, same-time media changes. Basic also risks missing such
source database changes. Use Full for stronger evidence or force a new
transfer of the selection. Verification reads may take considerable time.
This is a live filesystem. Even repeated scans cannot make it atomic.
If a file grows during the initial transfer, the app discards the unfinished
temporary copy, continues the rest of the list and retries after rechecking
the phone. For changed Media and Backups files, the app recalculates space
and verifies the updated version. The final inventory can
trigger one additional pass over changed files. Transfer totals can grow
when files grow or must be copied again. Verification still uses your chosen
level. Missing or renamed files, a changed database set or continued changes
can prevent publication. Let WhatsApp finish, refresh and use Resume to
review the changes before considering a new run.

Continuing an interrupted backup
--------------------------------
1. Keep the entire destination intact, including Metadata and History.
   Close the old app once idle. If using a separate copy of the updated
   app, select the existing adb.exe in Settings if needed.
2. On Backup, browse to the same top-level destination that contains the
   Phone- folders. Select Refresh and choose the same phone, installation
   and account. Check the current database time and warnings.
3. In History, select Refresh history and choose the matching Failed,
   Canceled or Incomplete attempt. Choose Resume. Verify offline works
   only on completed runs. Start Backup creates a different run.
4. Wait for the checks. Ready to reuse shows staged files and bytes that
   pass the selected checks. Planned transfer estimates remaining USB
   payloads. If the plan looks wrong, select No and check the destination,
   installation and attempt. No payload transfer begins before Yes.
5. A changed or rotated database set can be reviewed on Resume. Check the
   counts of new, updated and missing files. Accept only if you want the
   latest scanned databases and companions within the original scope.
   Missing files will be excluded from this run, including any missing
   Media or Backups files. Newly arrived Media and Backups files wait for
   a later backup. A selected current database must still be present and
   nonempty. Another rotation during copying can require another review.
6. On confirmation the app rechecks the plan. Superseded staging and the
   old attempt record are kept under Metadata/SetAside-... when needed.
   These files are outside the completed run and may consume disk space.
   The app keeps matching staged files and restarts unfinished files from
   zero. A file that was never staged and has vanished cannot be recovered
   by Resume. A newer successful run can make an older attempt incompatible.
7. Wait for completion and refresh History. The original run ID stays the
   same. Copied bytes count this attempt's transfers. Check the completed
   selection and use Verify offline to check the saved evidence.

Archive layout and history
--------------------------
Each phone identifier derives from its USB serial. Each installation and
account identifier derives from its storage root. Moving to another root
starts a separate archive. The Databases, Media and Backups trees contain
ordinary files. Protect your disk. People with access can read copied media,
paths and metadata. No custom encryption is applied. Files absent from the
phone remain on disk. This cumulative archive can contain stale files.

Keep the ENTIRE archive together, including Metadata and History. Never edit
the manifests or combine phone folders. Metadata/<UTC run ID>.json lists
membership in Items. For each completed entry Name is the original relative
path on Windows. For names with Windows-incompatible characters or endings,
OriginalName gives the exact Android path. The PC copy uses ~u followed by
four hexadecimal digits for each affected character. Always use the recorded
original when present. Do not decode a literal ~u sequence by guessing.
The phone remains unchanged. Origin and Reference identify the stored bytes.
Check History/<Origin>/<Reference> first. If that version has never moved,
use <Reference> below the installation folder. When reconstructing an old
snapshot, copy those bytes into a separate empty folder under Name, creating
parents as needed. Check Size and Hash (SHA-256 when present). Time is Unix
time in seconds. Keep all companions from the same run together. Identical
databases may share content under a different name. The current database
remains directly accessible when included. Never mix an old version with
the latest files solely by looking at directory names.

History keeps all attempts. Optional age flags are only reminders. Detailed
logging adds operation times and counts to run metadata. A preferred device
is identified by its short ID. You still choose when several phones appear.

Troubleshooting
---------------
* No device or unauthorized/offline status: unlock the phone, check the
  authorization prompt, USB cable, USB driver and debugging, then refresh.
  Network connections and emulators are excluded. Select one uniquely
  identifiable USB phone. A changed connection needs another refresh.
* USB connected and scanning: large libraries can take several minutes.
  Wait for Scan finished. The scanner reads metadata directly where supported
  and limits argument sizes on older phones. If the scan stops, check the
  Activity log for the failing operation and exit code before retrying.
* Missing files: scoped storage, work profiles, cloned apps, Private Space
  and Secure Folder can limit access. Only accessible conventional roots
  are scanned. Unsupported shells, names, long paths, symlinks and ambiguous
  or incomplete listings can stop a run. Use a shorter PC path if needed.
* A lost connection or a new ADB session stops the current attempt.
  Check the cable and use a direct USB port if the problem repeats.
  Follow Continuing an interrupted backup above. A pending publication
  rolls back on reopening the archive. Keep Metadata intact.
  Orphaned temporary files from abrupt termination can consume disk space.
* On a hash, disk or metadata error, keep the prior archive intact, check
  free space and write access, close competing writers and retry after a
  refresh. If metadata is damaged preserve the entire archive and choose
  a separate fresh folder. Never rely on an incomplete attempt.
