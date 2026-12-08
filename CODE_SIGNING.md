# Code Signing Policy

This project uses free open-source code signing provided by **[SignPath.io](https://signpath.io/)** with a certificate issued by **[SignPath Foundation](https://signpath.org/)** to verify release authenticity and eliminate Windows SmartScreen *"Unknown publisher"* warnings.

---

## What Is Signed

Official CI release artifacts built from tagged releases on `main`:
- **`EVGA-Z20-Controller-Setup.exe`** — Windows Setup Installer & Uninstaller (`Uninstall.exe`)
- **`EvgaZ20Controller.exe`** — Portable single-file Windows desktop & system tray application (both standalone and embedded inside the installer)

*Note: Development builds, historical releases prior to SignPath onboarding, or self-compiled binaries are unsigned.*

---

## Build & Signing Integrity

1. **Automated GitHub Actions Pipeline:** Official releases are compiled exclusively on GitHub-hosted `windows-latest` runners via [`.github/workflows/release.yml`](.github/workflows/release.yml) directly from the public source repository.
2. **Two-Stage Signing:** `EvgaZ20Controller.exe` is built and signed first, then embedded into `EVGA-Z20-Controller-Setup.exe`, which is signed afterwards so both the installer and the installed application carry valid Authenticode signatures.
3. **Origin Verification & HSM Key Storage:** SignPath verifies that submitted artifacts originate from the official GitHub Actions workflow. Private signing keys never leave SignPath's Hardware Security Module (HSM).
4. **Manual Approval:** Every release signing request requires explicit maintainer approval before the final signature is applied.

---

## Team Roles & Responsibilities

- **Repository Owner / Author / Reviewer / SignPath Approver:** Daryl Marcano (`DarylHotmail`)
- Multi-Factor Authentication (MFA) is required on both GitHub and SignPath for all signing approvals.

---

## How End Users Can Verify a Signature

1. Right-click **`EVGA-Z20-Controller-Setup.exe`** or **`EvgaZ20Controller.exe`** and select **Properties**.
2. Open the **Digital Signatures** tab.
3. Confirm the signer is **SignPath Foundation** and the signature status is valid (you can also compare SHA-256 hashes against `SHA256SUMS.txt` on each GitHub Release).

---

## Maintainer Setup Notes

### Option A: SignPath Foundation (GitHub Actions CI)
1. Apply at [https://signpath.org/](https://signpath.org/) for open-source signing for `https://github.com/DarylHotmail/evga-z20-led-controller`.
2. In your GitHub repository **Settings → Secrets and variables → Actions**:
   - Secret: `SIGNPATH_API_TOKEN`
   - Variable: `SIGNPATH_ORGANIZATION_ID`
   - Optional Variables: `SIGNPATH_PROJECT_SLUG` (defaults to `evga-z20-led-controller`), `SIGNPATH_SIGNING_POLICY_SLUG` (defaults to `release-signing`)
3. Push a version tag (e.g. `git tag v1.2.1 && git push origin v1.2.1`) to build, sign, and publish the release automatically.

### Option B: Local Authenticode Signing (`signtool.exe`)
If you have your own code-signing certificate installed in Windows or a `.pfx` file:

```powershell
# Using a certificate thumbprint in the Windows Certificate Store:
.\build.ps1 -SignCertThumbprint "<YOUR_CERT_SHA1_THUMBPRINT>"

# Or using a .pfx file:
.\build.ps1 -SignPfxPath "C:\path\to\cert.pfx" -SignPfxPassword "<PASSWORD>"
```
