# Fitbit Air transport

Air uses the existing Android pairing and opens Bluetooth sessions on demand to send bounded haptic pulses.
While Air is open, Test buzz reuses a secure session. Air returns the connection to Google Health when it goes to the background.

The transport includes [MIT-licensed code](src/main/resources/META-INF/air/MIT.txt). The bundled libraries come from [Golden Gate at `b8a6f25`](https://github.com/Google-Health-API/golden-gate/tree/b8a6f2552e12aaf92c1549dc88a41c9b7e73f1aa) under Apache 2.0 and include Mbed TLS (Apache 2.0) and lwIP (BSD 3-Clause). The [licenses and notices](src/main/resources/META-INF/air) ship in the APK.
