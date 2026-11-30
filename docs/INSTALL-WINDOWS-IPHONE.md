# Install PhoneBox on Windows and iPhone

This package builds on [PhoneBox by ersinkoc and contributors](https://github.com/ersinkoc/phonebox). The Windows agent and iPhone companion are prebuilt; you do not need Xcode or a compiler. The repository and its releases are private, so accept the owner's collaborator invitation and sign in to GitHub before downloading.

## 1. Start the Windows agent

1. Open the repository's **Releases** page and download `PhoneBox-Windows-x64.zip`. This build is for 64-bit Windows; Windows on ARM is untested.
2. Extract the whole ZIP into a folder you control, such as a folder under your user account. Run `PhoneBoxAgent.exe` from the extracted folder. Keep the other extracted files beside it.
3. Open the PhoneBox agent's settings from its tray icon. For the agent to start when you sign in, press **Win+R**, enter `shell:startup`, and place a shortcut to `PhoneBoxAgent.exe` in that folder.

## 2. Install the iPhone app

1. Install [AltStore Classic on Windows and your iPhone](https://faq.altstore.io/altstore-classic/how-to-install-altstore-windows). Follow its instructions for Apple software, trusting the phone, and enabling Developer Mode if required.
2. Download `PhoneBox-iPhone-unsigned.ipa` from the same private release to the iPhone's Files app. The IPA is unsigned; AltStore signs it using your own Apple account. Do not send anyone your Apple password or signing credentials.
3. Keep the iPhone unlocked and connected to the computer with a data cable, with AltServer running. In AltStore on the iPhone, open **My Apps**, tap **+**, and select the IPA. If updating, keep the existing app installed.
4. AltStore Classic apps signed with a free Apple account normally expire after seven days and need refreshing. See [AltStore's instructions](https://faq.altstore.io/altstore-classic/your-altstore).

## 3. Pair and use

1. On the computer, enable **Wi-Fi & Tailscale** in the agent and choose **Pair a phone over Wi-Fi**. For initial pairing, the phone and computer must be on the same local network or Tailscale; a cable can be used afterward.
2. Open PhoneBox on the iPhone, scan the pairing QR code, compare the check codes, and confirm the pairing. Allow Local Network access when prompted. The pairing token and certificate belong to your own setup; never share them.
3. Hold near the top of the panel for about a second to show the paired-computer settings button. Spotify's Like and playlist actions require connecting your own Spotify account in the desktop agent. The sleep-specific night screen requires the updated agent and iPhone app; signal delivery before sleep depends on the connection still being available.

This experimental iPhone app requires iOS 15 or later. Other phone models, Windows versions, and network setups may behave differently. If the phone is not detected by AltStore, try another USB port or data cable and confirm the phone is unlocked and trusted.
