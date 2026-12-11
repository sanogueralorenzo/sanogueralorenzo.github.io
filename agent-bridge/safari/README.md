# Agent Bridge for Safari

The macOS app packages the shared extension. The bridge passes a one-time code
to the app at startup. The extension reads it through native messaging. Pairing
expires after ten minutes. The paired browser keeps its token across restarts.

## Build

Run from `agent-bridge` on macOS with Xcode 26 and a signing certificate for
the team in `safari/__init__.py`. For local development, use an Apple Development
certificate and an empty output directory.

```sh
python3 -m safari.build /tmp/agent-bridge-dev
```

Copy **Agent Bridge for Safari.app** into `~/Applications`, open it and choose
**Enable in Safari**. Start the bridge and open its Safari popup.

## Release

Use a Developer ID Application certificate and a Keychain profile configured
with `xcrun notarytool store-credentials`. Bump the manifest version for each
new release.

```sh
python3 -m safari.build /tmp/agent-bridge-release --notary-profile agent-bridge
```

Publish the resulting `Agent-Bridge.zip` on GitHub Releases under the printed
tag. The installer checks the bundle identifier, publisher, signature, version
and Gatekeeper assessment before replacing the installed app.
