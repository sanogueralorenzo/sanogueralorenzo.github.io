# Air

![Air’s blue vibration mark beside cards for calls, calendar, email, and app notifications](docs/banner.png)

Air is an unofficial Android app that makes your Fitbit Air buzz for incoming calls, calendar reminders, email, and selected app notifications.

Pair the band in Google Health first. In Air, allow Nearby devices and notification access, try a pattern under **Test buzz**, then turn on the switch next to **Air**. Choose which apps can send each kind of alert.

Incoming phone and app calls buzz three times, pause for three seconds, buzz twice, pause for two seconds, then buzz once. Air stops early when it detects that ringing has ended. Calendar reminders buzz twice, and email and other notifications buzz once.

Air skips wrist alerts while you’re using your phone and follows Android’s Do Not Disturb and silent channels. Allow contacts if you want calls from favorites to buzz during Do Not Disturb.

Air runs locally and keeps only your settings. It uses the [unofficial Fitbit Air Android SDK](https://github.com/ThoreKoritzius/fitbit-air/tree/main/android/core), which may change with firmware updates.

Requires an ARM64 device running Android 13 or newer. From this directory, run `./gradlew :app:installDebug`.

Air is an independent project unaffiliated with Fitbit or Google.
