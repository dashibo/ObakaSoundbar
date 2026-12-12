# Taskleisten-Prototyp (Phase 0)

Klärt die riskanteste Frage des Plans: Lässt sich ein eigenes WPF-Fenster stabil in die
Windows-11-Taskleiste setzen – transparent, neben dem Infobereich und neben anderen Widgets
(z. B. SteelSeries GG), und übersteht es einen Explorer-Neustart?

Das Widget zeigt echte Daten: Gesamtlautstärke und Name des Standard-Ausgabegeräts.

## Starten

```powershell
dotnet run --project spikes/TaskbarSpike
```

Optionen: `--overlay` startet im Fallback-Modus, `--diag` öffnet gleich das Diagnosefenster.
Das Log steht in `spike.log` neben der EXE.

## Bedienung

| Aktion | Wirkung |
| --- | --- |
| Mausrad | Lautstärke ±2 % |
| Mittelklick | Stumm an/aus |
| Linksklick | Diagnosefenster |
| Rechtsklick | Menü: neu andocken, Modus wechseln, Beenden |

## So funktioniert es

- `TaskbarHost` macht das Fenster zum Kind von `Shell_TrayWnd` (WS_CHILD + `SetParent`) – derselbe
  Weg wie das SteelSeries-Widget, das selbst ein WinForms-Kindfenster der Taskleiste ist.
- Position: rechte Kante = linke Kante von `TrayNotifyWnd`, dann weiter nach links an jedem fremden
  Widget vorbei, das direkt daneben sitzt.
- Ein verstecktes Top-Level-Fenster empfängt `TaskbarCreated` (Explorer-Neustart); zusätzlich prüft ein
  Watchdog alle 750 ms Parent, Taskleisten-Handle und Position.
- Transparenz: WPF `AllowsTransparency` (Layered Window). Das funktioniert für Kindfenster nur dank
  `supportedOS` Windows 10 in `app.manifest`.
- Fallback-Modus „Overlay“: Top-Level-Fenster, dessen Besitzer die Taskleiste ist, immer topmost.

## Testliste

- [x] Einbetten, transparent, neben SteelSeries GG (2560×1440, 100 %)
- [x] Mausrad, Mittelklick, Rechtsklick-Menü mit echter Maus
- [x] Explorer-Neustart: Task-Manager → „Windows-Explorer“ → Neu starten

**Ergebnis Phase 0 (12.12.2026): Go** – das Taskleisten-Widget wird als eingebettetes Kindfenster gebaut.
- [ ] Hell/Dunkel und Akzentfarbe wechseln (Einstellungen → Personalisierung → Farben)
- [ ] Skalierung 125 % / 150 %
- [ ] Vollbild-Spiel: Widget darf nicht darüber liegen
- [ ] Overlay-Modus als Vergleich
