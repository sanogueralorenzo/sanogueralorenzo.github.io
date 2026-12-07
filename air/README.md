# Air

![Air wristband logo beside cards for incoming calls, calendar events, and third-party apps](docs/banner.png)

Air is an unofficial Android app that makes your Fitbit Air buzz three times for incoming calls, twice for calendar reminders, and once for email and selected app notifications. The call pattern repeats at four and eight seconds if the call is still ringing.

Pair the band in Google Health first. In Air, allow Nearby devices and notification access, try a pattern under **Test buzz**, then turn on the switch next to **Air**. Under **Incoming calls**, manage phone calls and app calls separately. Choose apps under **Calendar reminders**, **Email alerts**, and **App notifications**. Recognized calendar and email apps appear first in their respective lists.

Air skips wrist alerts while your phone is awake and unlocked. It follows Android’s Do Not Disturb and silent channels. Contacts access is optional and is used to verify favorite callers during Do Not Disturb. Calls with no verifiable contact stay silent while Do Not Disturb is on.

During calls, Air skips calendar, email, and app alerts. Calendar reminders have their own one-minute cooldown. Email and app alerts share a one-minute cooldown that resets when you unlock your phone.

Air runs locally and keeps only your settings. It uses an [unofficial Bluetooth transport](transport/README.md) that may change with firmware updates.

Requires an ARM64 device running Android 13 or newer. From this directory, run `./gradlew :app:installDebug`.
