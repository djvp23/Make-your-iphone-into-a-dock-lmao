# Build for iPhone XR from Windows

The experimental iOS companion already supports iOS 15 and later; an iPhone XR running a supported version meets that target. It still needs a real-device build and a signature before it can be installed. This workflow produces an **unsigned device IPA**, not an installable signed app.

1. Put this checkout, including `.github/workflows/ios-device-unsigned.yml`, in a GitHub repository you control. Enable GitHub Actions if needed.
2. In **Actions**, run **iOS device IPA (unsigned)** and download the `phonebox-ios-device-unsigned` artifact. The workflow builds the iPhoneOS target on a GitHub-hosted Mac and checks for the ARM64 executable and panel assets.
3. Extract `PhoneBox-unsigned.ipa` from the downloaded artifact. Use a trusted Windows iOS sideloading tool to sign and install it with your own Apple account. Follow that tool's instructions on your own device; do not put Apple credentials or signing certificates in this repository or the workflow. A free Apple account has device/app limits and temporary provisioning.
4. Start the PhoneBox Windows agent and enable **Wi-Fi & Tailscale**. Pair using the QR code on the same network. USB can be used after the initial network pairing; Windows needs Apple Mobile Device Support, and the phone must be unlocked and trusted.

See [README.md](README.md) for pairing, USB, security, and the current iOS limitations. The app is experimental: this workflow has not been run on an iPhone XR, and Android-specific features remain unavailable. A Simulator artifact is not a device IPA. A signed installation also depends on Apple account, device trust, and sideloading-tool requirements.

PhoneBox settings and pairing credentials live on your devices, not in this repository. Do not commit local `config.json` files, pairing QR codes, certificates, provisioning profiles, or signed IPAs. Git ignore rules reduce accidental additions; they do not remove files already tracked or committed.
