# Obaka Soundbar

Lautstärkemixer für Windows 11, der nur die Apps zeigt, die gerade Ton ausgeben, und als
Widget in der Taskleiste sitzt. Plan und Design-Preview: [plan/index.html](plan/index.html).

## Aufbau

| Ordner | Inhalt |
| --- | --- |
| `src/ObakaSoundbar.App` | Die App: Taskleisten-Widget, Tray-Icon, Mixer-Flyout und Einstellungen (v0.9) |
| `src/ObakaSoundbar.Core` | Audio-Kern ohne UI: Sessions, Pegel, App-Erkennung, Medien-Infos |
| `src/ObakaSoundbar.DebugView` | Debug-Ansicht, die den Kern live zeigt (Ergebnis von Phase 1) |
| `spikes/TaskbarSpike` | Prototyp fürs Einbetten in die Taskleiste (Phase 0, Ergebnis: Go) |
| `tests/ObakaSoundbar.Core.Tests` | Unit-Tests für die Logik ohne Windows-Abhängigkeit |

```powershell
dotnet run --project src/ObakaSoundbar.App -- --open
dotnet run --project src/ObakaSoundbar.DebugView
dotnet test
```

## Mixer-Flyout (Phase 2)

- Tray-Icon: Linksklick öffnet/schließt den Mixer, Rechtsklick zeigt das Menü (Windows-Mixer,
  Soundeinstellungen, Beenden). Ein zweiter Start öffnet den Mixer der laufenden Instanz.
- Flyout über dem Infobereich, Acrylic-Hintergrund per DWM (ab Windows 11 22H2, sonst einfarbig),
  folgt Hell/Dunkel und Akzentfarbe live. Schließt bei Fokusverlust oder Esc.
- Gesamtlautstärke des Standardgeräts, Filter „Aktiv / Alle Apps“, pro App Cover mit App-Badge,
  Titel, Zurück/Pause/Weiter, Stumm (Klick aufs Bild oder Lautsprecher), Slider und Live-Pegel.
  Mausrad über einem Slider ändert die Lautstärke um 2.
- Abtastung 30 Hz bei offenem Mixer, 4 Hz im Hintergrund.
- Eigene Fluent-Styles statt WPF-UI (nicht im lokalen NuGet-Cache): `Themes/Controls.xaml`,
  Farben aus `Shell/ThemeManager.cs`.

## Taskleisten-Widget (Phase 3, v0.5 = MVP)

- `Shell/TaskbarHost.cs` (aus dem Prototyp) setzt `Widget/WidgetWindow` als Kindfenster in die
  Taskleiste, links neben den Infobereich und andere Widgets (z. B. SteelSeries GG), und dockt nach
  einem Explorer-Neustart neu an.
- Größen: **Kompakt** = Gesamtlautstärke und Ausgabegerät; **Standard** = zusätzlich Mini-Equalizer
  und Titel der App im Fokus (spielende Medien, sonst lauteste App); **Erweitert** = zusätzlich
  Zurück/Play/Weiter. Akku und Mikrofon folgen in Phase 4.
- Klick: Mixer öffnet sich bündig über dem Widget · Mausrad: Gesamtlautstärke ±2 % ·
  Strg + Mausrad: nur die App im Fokus · Mittelklick: stumm · Rechtsklick: Menü.
- Größe und Sichtbarkeit wählt man im Menü; gespeichert in `%APPDATA%\ObakaSoundbar\settings.json`.
  Zum Ausprobieren ohne Speichern: `--widget compact|standard|extended`.
- Abtastung: 30 Hz bei offenem Mixer, 12 Hz wenn etwas spielt (Equalizer), sonst 4 Hz.
- Log: `soundbar.log` neben der EXE.

## Audio-Kern (Phase 1)

- `AudioSessionService` – eigener MTA-Thread; scannt jede Sekunde die Sessions **aller** aktiven
  Ausgabegeräte (Core Audio per COM-Interop, ohne NAudio) und tastet Pegel, Lautstärke und Stumm
  mit 30 Hz ab (4 Hz, wenn das Fenster minimiert ist). Sessions werden pro App gruppiert:
  Hilfsprozesse (Browser, Electron) zählen zum obersten Prozess mit derselben EXE.
- `AudibilityTracker` – „spielt“ ab 300 ms Pegel über 0,001, „still“ nach 600 ms darunter,
  „aktiv“ bis 10 s nach dem letzten Ton.
- `AppIdentity` – Name aus der Dateibeschreibung der EXE, IDs für die Medien-Zuordnung:
  EXE-Name, AppUserModelId bei Store-Apps und die AppUserModelIds der Fenster (z. B. Firefox).
- `MediaService` – Windows-Mediensteuerung: Titel, Interpret, Cover, Play/Pause/Weiter.
- `MediaMatcher` / `MixerService` – führt beides zu einem Mixer-Zustand zusammen.

Hinweis: Auf dem Entwicklungsrechner ist keine NuGet-Quelle eingerichtet; es werden nur Pakete aus
dem lokalen Cache verwendet (.NET 10, Windows SDK 19041, CommunityToolkit.Mvvm 8.4, xUnit 2.9).

## Headset und Geräte (Phase 4, v0.6)

- **Akku:** `Core/Headset/HeadsetService` fragt alle 30 s ab. Zuerst SteelSeries-Dongles per HID
  (herstellerspezifische Schnittstelle, Usage-Page 0xFFC0, Statusbefehl `0xB0`), sonst den Akkustand,
  den Windows für Bluetooth-Geräte kennt.
  - Arctis Nova 5 (PID 0x2232): Antwort `00 B0 03 03 62 03 …` → Byte 4 = Akku in % (bestätigt: 98 %).
  - Byte 3 wird wie bei der Nova 7 als Status gelesen (`00` aus, `01` lädt, sonst an). **Laden und
    Ausschalten sind für die Nova 5 noch nicht bestätigt**: Jede Änderung der Rohdaten steht in
    `soundbar.log` („Headset-Rohdaten …“).
  - Bluetooth-Akku ist eingebaut, aber ohne Bluetooth-Headset noch nicht getestet.
- **Warnungen:** Windows-Benachrichtigung bei 15 % und 5 % (je einmal pro Entladung) und bei
  „voll geladen“. Abschaltbar im Menü.
- **Widget:** Akku-Segment links (in „Kompakt“ allein, wie SteelSeries GG), in „Erweitert“ zeigt die
  Lautstärke-Zeile den Mikrofon-Status. „Akku im Widget anzeigen“ im Menü.
- **Ausgabegerät wechseln:** Knopf im Mixer-Kopf und Liste im Menü; setzt das Standardgerät für alle
  Rollen über die (undokumentierte, seit Windows 7 stabile) `IPolicyConfig`-Schnittstelle.
- **Mikrofon:** Stumm-Knopf unten im Mixer und im Menü (Standard-Aufnahmegerät).

## Komfort (Phase 5, v0.9)

- **Einstellungen** (Menü → „Einstellungen …“, oder `--settings`): Fenster mit Mica-Hintergrund im Stil
  der Windows-Einstellungen. Alles wirkt sofort und landet in `settings.json`.
- **Tastenkürzel** (global, frei belegbar; Klick auf das Feld, dann Kombination drücken, Entf löscht):
  Mixer `Win+Alt+V`, Mikrofon `Win+Alt+N`, nächstes Ausgabegerät `Win+Alt+O`, alles stumm (frei).
  Bewusst nicht Strg+Alt: Das ist auf deutschen Tastaturen AltGr (AltGr+M = µ). Belegte Kombinationen
  werden rot markiert. Rückmeldung als kleine Einblendung über der Taskleiste.
- **Mit Windows starten**: Eintrag unter `HKCU\…\Run` mit `--autostart`.
- **Lautstärke pro App merken** (`Core/Mixer/VolumeMemory`): pro EXE gespeichert und beim nächsten
  Start der App wiederhergestellt. Beim Start von Soundbar wird nur aufgezeichnet, damit Änderungen
  aus der Zwischenzeit nicht überschrieben werden.
- **Akzentfarbe aus dem Cover** (`Core/Media/CoverColor`): kräftigster Farbton des Covers, für Dunkel
  aufgehellt, für Hell abgedunkelt; graue Cover behalten die Windows-Akzentfarbe.

## Release und Updates (Phase 6)

- **Download:** `ObakaSoundbar.exe` von der Release-Seite. Eine einzelne Datei (~25 MB), braucht die
  [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) – fehlt sie, zeigt
  Windows beim Start einen Hinweis mit Download-Link.
- **Version:** steht nur in `Directory.Build.props` und muss zum Tag passen.
- **Release:** Tag `vX.Y.Z` pushen → `.github/workflows/release.yml` testet, baut die EXE, schreibt
  `ObakaSoundbar.exe.sha256` und legt das Release an. Testversionen nur als Entwurf oder
  `--prerelease` veröffentlichen, die App ignoriert beide.
- **Update-Prüfung** (Einstellungen → Updates, standardmäßig aus): höchstens alle 20 Stunden, fragt
  anonym `api.github.com/repos/<repo>/releases/latest`. Installiert nur nach Bestätigung, nur die
  fertige EXE und nur, wenn die SHA-256-Prüfsumme stimmt; die alte EXE wird zu `.old` und beim
  nächsten Start gelöscht.
- **Gemessen** (v0.9, Leerlauf, Widget an): CPU 0,1 %, Speicher ~82 MB privat. Ziel aus dem Plan
  waren 60 MB; WPF selbst braucht den Großteil davon.
