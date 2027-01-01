# Runbook: the Android app

[Blocwerk for Android](https://github.com/zannagh/blocwerk-companion/tree/main/android) is this website in a Trusted
Web Activity (package `me.zannagh.blocwerk`). It opens blocwerk.app only. Android shows the site in it without the
browser's bar, and opens links to the site in it, once the site vouches for the app's signing key in
`/.well-known/assetlinks.json`.

## Setting

| Variable | Value |
| --- | --- |
| `BLOCWERK__ANDROIDAPP__CERTFINGERPRINTS` | SHA-256 fingerprints of the signing keys, separated by commas |

- **Kubernetes (chart):** `web.env.BLOCWERK__ANDROIDAPP__CERTFINGERPRINTS`.
- **Compose:** `ANDROID_APP_FINGERPRINTS` in the box's `.env`.

A fingerprint is public, not a secret. It is 32 bytes in hex (`AB:CD:…`), as the app's release job or
`keytool -list -v -keystore <file>` prints it; anything else stops the start. Name both the key of the downloaded APK
and, once the app is in the Play Store, the Play app signing key (Play Console → App integrity).

## Start page

The app starts at `/open`, as the installed web app does: a redirect to the walls list, or for a signed-out visitor to
what a guest can browse. The server must have `/open` before an app that starts there is handed out.

## Check

`curl -i https://blocwerk.app/.well-known/assetlinks.json` answers 200 with the fingerprints, with no redirect and no
sign-in (404 while none is set). Android checks the file when the app is installed, so install the app again; it then
opens without the browser's bar.
