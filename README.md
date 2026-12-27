# SN MultiPiP Tabs · Beta

**Multiple floating video previews in Google Chrome for macOS and Windows.**

Developed by Stergios Nikolaou | SN_Productions.

Each preview follows the particular browser tab you select, even if you switch to another tab. The local companion displays each selected source in its own resizable, movable, always-on-top macOS window. Up to six previews are supported by the prototype; two independent sources were tested on a Mac mini M4 Pro.

## Downloads

### Windows x64 v0.2.4 Beta 4 — seeking testers

[Download the Windows x64 Beta 4 installer](https://github.com/stergiosnikol/SN-MultiPiP/releases/tag/v0.2.4-windows-beta.4).

Previous: [Windows x64 Beta 3](https://github.com/stergiosnikol/SN-MultiPiP/releases/tag/v0.2.3-windows-beta.3) · [Windows x64 Beta 2](https://github.com/stergiosnikol/SN-MultiPiP/releases/tag/v0.2.2-windows-beta.2) · [Beta 1](https://github.com/stergiosnikol/SN-MultiPiP/releases/tag/v0.2.0-windows-beta.1).

Built and tested in a Windows x64 GitHub Actions runner: [native helper, fullscreen window stacking, keyboard routing, playback controls, installer and uninstaller](https://github.com/stergiosnikol/SN-MultiPiP/actions/runs/52138231370). Full Chrome integration and compatibility with Windows 10 22H2/11 need real-world beta testers. The installer is not publisher-signed. Do not disable SmartScreen, Defender or other protections to install it.

1. Close all floating previews before updating. Run the installer only if your system permits it. It installs per-user, registers only the local native messaging host, and includes the unpacked extension.
2. In Chrome open `chrome://extensions`, enable Developer mode if you choose to use an unpacked extension, and click Load unpacked. Select the installed `extension` folder (default: `%LOCALAPPDATA%\SN_Productions\SN MultiPiP Tabs\extension`). Pin **SN MultiPiP Tabs**. For an existing installation, reload the existing extension instead of adding a duplicate.
3. Play a video and click the extension. Repeat in another tab. Use **Full Screen / Restore** to expand one preview with others on top, and **−10s**, **Play / Pause**, **+10s** or **↩ Back to Tab** from each floating preview. Close each floating window when finished. Report Windows version, Chrome version, expected/actual behavior and any errors without including private images or content.
4. Uninstall: remove **SN MultiPiP Tabs** in Chrome Extensions, then uninstall the application from Windows Settings → Apps.

### macOS Apple Silicon Beta

[Download v0.2.4 for Apple Silicon macOS](https://github.com/stergiosnikol/SN-MultiPiP/releases/download/v0.2.4/SN_MultiPiP_Tabs_v0.2.4_macOS_ARM64.zip)

**New in v0.2.4 for macOS and Windows:** Click a floating preview to focus it, then use **←** to rewind 10 seconds, **→** to advance 10 seconds, or **Space** to play/pause. Only the focused preview is controlled. No global keyboard hooks or new permissions.

**New in v0.2.3 for macOS and Windows:** **Full Screen / Restore** maximizes one preview in the current desktop while all other previews stay visible above it. Restoring returns the original dimensions and pin preferences. Expanding another preview restores the first one. **−10s**, **Play / Pause**, **+10s** and **↩ Back to Tab** remain available.

## macOS requirements

- macOS 14 or newer on Apple Silicon (ARM64)
- Google Chrome 116 or newer (tested on Chrome 159)
- Permission to load an unpacked Chrome extension through Developer mode
- No separate framework, Python runtime, or third-party package needed for the prebuilt release

## macOS installation

1. Extract the entire ZIP into a permanent folder, such as your Documents folder. Keep the companion app and `extension` folder together. Do not move or delete the folder after installation.
2. In Terminal, run `bash ` followed by the path to the extracted `register-host.sh` (drag the script into Terminal after typing `bash `, then press Return). This registers one user-level Chrome Native Messaging host, restricted to the included extension ID. It does not modify existing extensions or grant screen recording permission.
3. In Chrome open `chrome://extensions`, enable Developer mode only if you choose to use an unpacked extension, and click **Load unpacked**. Select the extracted `extension` folder. Pin **SN MultiPiP Tabs** in Chrome's Extensions menu.
4. Open a video in a normal tab and click SN MultiPiP Tabs. Switch to a second tab, play another video, and click the same icon again.
5. Use **Full Screen / Restore** (or the green zoom button) to fill the desktop with other previews on top. Use **−10s**, **Play / Pause**, **+10s** or **↩ Back to Tab** on the floating window. Close a floating window, or click the extension on that source tab again, to end its preview. Closing or navigating the source tab also stops that capture. If automatic cropping is imperfect, click **Crop video** on the floating window and drag a rectangle over the video, or **Reset** to show the full tab.

This is a development beta, distributed outside the Chrome Web Store. The native helper is locally ad-hoc signed, not Apple-notarized. macOS may block downloaded executables; if that happens, do not disable system security protections. This release has been verified on the developer's Mac, not on a fresh machine downloaded from GitHub.

## Privacy and limitations

- The extension accesses a tab only after you explicitly click the extension on that tab. Video frames pass in memory to the local native helper via Chrome Native Messaging. No remote server, recording, microphone capture, or audio capture. Audio remains with the source browser.
- The extension uses `activeTab`, `scripting`, `tabCapture`, `offscreen`, and `nativeMessaging`; it declares no persistent website host permissions. The helper is authorized for its exact extension ID only.
- This is a local video preview, not the browser's built-in Picture-in-Picture API. It displays the selected tab/cropped region; the transport controls operate the selected source video on macOS and Windows. Some restricted or embedded players may not expose those controls; live streams without a seekable range cannot seek. Leave source tabs open. Protected video, sites that pause background media, layouts that change size, and different browsers may not work as expected. Keep private previews out of any unrelated full-display sharing.
- The tested version displayed two distinct sample videos separately and kept the first source after changing tabs. macOS v0.2.2 was tested with a silent local video (20s → 10s → 20s, play, pause, Back to Tab); macOS v0.2.3 was verified with two local Chrome previews, expansion in either direction, Restore, green zoom and window stacking. Windows v0.2.3 passed native window stacking and installer tests on a Windows runner; full Windows Chrome integration still needs beta testers. macOS v0.2.4 was verified using the keyboard with two independent local Chrome previews. Windows v0.2.4 passed native keyboard routing, native messaging, JavaScript and installer/uninstaller checks on the Windows runner. Full Windows Chrome integration still needs beta testers. Compatibility across sites is still being evaluated.

## macOS uninstall

Close all previews. Remove only **SN MultiPiP Tabs** from `chrome://extensions`. Remove the specific `com.snproductions.multipip_tabs.json` file from `~/Library/Application Support/Google/Chrome/NativeMessagingHosts/` if you no longer want the helper, then remove the extracted application folder. Leave other extensions, browser settings and native hosts untouched.

## macOS release format

The ZIP contains the unpacked Chrome extension, compiled native companion, registration script, and these instructions. No browser profile, user media, captured frames, or personal settings are included. The native helper is distributed as a binary in this beta.
