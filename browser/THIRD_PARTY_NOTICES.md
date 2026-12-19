# Third-party notices

Browser derives from Paul Davis's [Crest](https://github.com/pauljoda/Crest),
licensed under the [Mozilla Public License 2.0](LICENSE).
The sidebar's projected reorder layout, pinned slots, folder nesting bands and feedback,
floating drag-preview host, activation handoff and motion roles adapt the matching Crest components.
Space-picker displacement and native edge scrolling also adapt Crest's implementations.
Creating a folder around a Current Tab follows Crest's atomic folder-and-items intent.
Measured folder/split previews, collapsed-folder resident-tab paths, and proportional
content split insertion also adapt Crest's sidebar and split-view components.

The GitHub live folder adapts response formats and selectors from
[Zen Browser](https://github.com/zen-browser/desktop/blob/2ad194525da74d7f00609a424d93a3c7db430d21/src/zen/live-folders/providers/GithubLiveFolder.sys.mjs),
also under MPL-2.0.

The downloadable [uBlock Origin Lite](https://github.com/uBlockOrigin/uBOL-home)
Safari extension is copyright Raymond Hill and licensed GPL-3.0-or-later.
Browser downloads the official Safari release at runtime. Its archive includes
the license, source code and filtering data.
Browser adapts runtime detection for WebKit's extension URL scheme, selects Complete
filtering with EasyList Spanish, and adds a native startup handshake and a
manifest for loading page filters alongside Browser's cached network rules;
filtering algorithms and rules are unchanged.
The matching upstream build sources are linked from that release's repository
(including its pinned `uBlock` submodule).

The app uses Apple system frameworks, including WebKit, SwiftUI, Translation,
AuthenticationServices, CoreLocation, MediaPlayer, and UserNotifications.
[XcodeGen](https://github.com/yonaskolb/XcodeGen) is an MIT-licensed build tool
and is not shipped inside the app.

The onboarding site icons for Gmail, Calendar, YouTube, Figma, Slack, Notion and Spotify
come from [SVG Logos](https://github.com/gilbarbara/logos). The logos belong to their respective owners.
