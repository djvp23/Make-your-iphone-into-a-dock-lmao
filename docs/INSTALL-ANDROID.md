# Install PhoneBox on Windows and Android

This package builds on [PhoneBox by ersinkoc and contributors](https://github.com/ersinkoc/phonebox). Accept the owner's collaborator invitation and sign in to GitHub to access the private repository's Releases page.

1. On a 64-bit Windows computer, download and extract `PhoneBox-Windows-x64.zip`, then run `PhoneBoxAgent.exe`. See [Windows and iPhone setup](INSTALL-WINDOWS-IPHONE.md) for startup instructions.
2. On the Android phone, download `PhoneBox-Android.apk` from the same release. Open it and, if Android asks, allow your browser or file manager to install the app. Android 5.0 or later is required.
3. Enable **Wi-Fi & Tailscale** in the computer agent and choose **Pair a phone over Wi-Fi**. Open PhoneBox on the phone, scan the QR code and compare the check codes. Both devices need a reachable local network or Tailscale connection for initial pairing.

This release-configuration APK is signed with a build-only debug key, not the original project's release key. It cannot update an installation signed with a different key. Removing an existing installation can erase its app data and pairing, so back up what you need first. Future builds signed with a different debug key may also require a reinstall. The Windows sleep signal is best-effort and requires the updated agent and phone app to be connected before sleep; it has not been tested on physical Android hardware.
