# Yandex Music W10M — Metro WebView edition

This branch changes the app into a lightweight Windows 10 Mobile shell for the Yandex Music website.

- Opens https://music.yandex.ru/ inside the app.
- No manually entered OAuth token and no custom API client are used by the app UI.
- Sign-in, library and playback are handled by the website.
- Provides Metro-style header and Back, Refresh and Home controls.

## Compatibility note

The app targets the Windows 10 UWP WebView control. Windows 10 Mobile 1703 uses an older Edge engine, so current Yandex Music web features may not all work. This branch needs an ARM build and on-device testing on build 15063 before it can be called compatible.
