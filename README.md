# HDMI Viewer

Lekki podgląd na żywo obrazu i dźwięku z grabbera HDMI na USB (UVC/UAC, np. MacroSilicon MS2131).
Tylko podgląd: program nie nagrywa i nie streamuje. Działa na Windows 10/11 z .NET Framework 4.8 i nie wymaga instalacji.

## Budowanie

- `build.bat` kompiluje wbudowanym `csc.exe` z .NET Framework.
- Można też użyć `dotnet build HdmiViewer.csproj -c Release`.

Wynik to `HdmiViewer_v<wersja>.exe` w katalogu głównym. Numer wersji jest w pliku `VERSION`.

## Obsługa

| Klawisz / akcja | Działanie |
|---|---|
| F11, Alt+Enter, dwuklik | pełny ekran (Esc – wyjście) |
| F12 | zrzut klatki do `Obrazy\HDMI Viewer` i do schowka |
| Ctrl+M | wycisz / włącz dźwięk |
| Ctrl+T | zawsze na wierzchu |
| F5 | odśwież listę urządzeń |
| kółko myszy nad obrazem | głośność ±5% |

Zanim uruchomisz program, zamknij OBS i VLC. Urządzenie UVC może być otwarte tylko przez jeden program naraz.

Ustawienia są zapisywane w `%AppData%\HdmiViewer\settings.ini`.

## Pobieranie

Gotowy plik `.exe` jest w zakładce [Releases](https://github.com/czerwusp-dev/HDMI-Viewer/releases).

## Licencja

MIT – zobacz [LICENSE](LICENSE).
