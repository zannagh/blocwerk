# Runbook: iPhone push (APNs)

The server sends the companion app's notifications through Apple Push Notification service (APNs), next to Web Push
for browsers. It sends the same notices, to the same people, with the same opt-outs (the profile's notification list).
Until an APNs key is configured nothing goes to Apple. The app still registers its device token, so phones get push
as soon as the key is set.

## What you need from the Apple developer account

1. **Push Notifications on the App ID** `me.zannagh.blocwerk.ios` (Certificates, Identifiers & Profiles →
   Identifiers), and an App Store profile made after that (the app's side; see the companion repo's README).
2. **An APNs auth key** (Keys → +, tick *Apple Push Notifications service (APNs)*). Download the `.p8` once and note
   its **Key ID**. The **Team ID** is shown at the top right of the account.
   - Recommended: a key of its own for APNs, so it can be revoked without touching Sign in with Apple. One key with
     both services ticked works too: the server only reads the values below.
   - The key is valid for the sandbox and production gateways alike; no certificate is needed.

## Settings (environment only)

| Variable | Value |
| --- | --- |
| `APNS__KEYID` | the Key ID (10 characters) |
| `APNS__TEAMID` | the Team ID |
| `APNS__PRIVATEKEY` | the `.p8` text: the PEM as is, the PEM on one line with `\n` for the line breaks, or only the base64 body |
| `APNS__TOPIC` | optional, the app's bundle id; empty = `me.zannagh.blocwerk.ios` |

Never put these in an `appsettings*.json` file (a section there wins over the environment). Where they go:

- **Kubernetes (chart):** add the keys to the existing app secret (`secrets.app`, by default `blocwerk-app`), next
  to `VAPID__*`. Restart the web deployment.
- **Compose:** add them to the box's `.env` (append; never print it). `docker/docker-compose.prod.yml` maps them in.

Keep the `.p8` out of the repo, chat and tickets; it is a credential.

## Check

The web container logs one line at startup:

- `APNs is on: key <KEYID>, topic me.zannagh.blocwerk.ios.`: configured.
- `APNs is off: no key configured …`: a value is missing.
- `APNs is off: APNS__PRIVATEKEY is not a P-256 private key (.p8) …`: the key text is damaged (often lost line
  breaks: use the `\n` form or only the base64 body).
- `APNs is suppressed: this is the staging copy.`: the staging copy never sends.

Then trigger a notice for a phone (for example a comment on a boulder its owner set, by someone else) and watch the
log: a refused send logs `APNs send to device … dropped` with Apple's reason.

## How sending works

- After the change that triggers a notice is saved, the recipients are resolved and one send per device token is
  put on an in-memory queue (as Web Push does). A background sender drains it with a few sends at a time. A send
  never holds up the request. A restart loses what is still queued (seconds at most).
- HTTP/2 to `api.push.apple.com`, or `api.sandbox.push.apple.com` for builds run from Xcode (the app says which).
  The provider token (ES256 JWT) is reused for 50 minutes.
- `410 Unregistered` or `400 BadDeviceToken` / `DeviceTokenNotForTopic`: the token is deleted. `429` and `5xx`:
  tried again after 2 s and 10 s, then dropped. `403 ExpiredProviderToken`: a new provider token, one more try.
  `403 InvalidProviderToken` means key id, team id and key do not belong together.
- Tokens are deleted with the account and with the device key that registered them (revoking it under
  *Settings → API keys* also stops its pushes).

## Rotating or revoking the key

Make the new key, replace the three values, restart. Revoke the old key in the developer account afterwards. Stored
device tokens stay valid; they do not depend on the key.
