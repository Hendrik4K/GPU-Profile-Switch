<p align="right"><a href="README.de.md"><img src="docs/flag-de.svg" height="22" alt="Deutsch" title="Deutsch"></a>&nbsp;<a href="README.md"><img src="docs/flag-gb.svg" height="22" alt="English" title="English"></a></p>

# <img src="docs/icon.png" height="40" alt=""> GPU-Profile – MSI-Afterburner-Profile auf einer Stream-Deck-Taste

Sieh, welches gespeicherte Profil auf deiner Grafikkarte liegt, dazu Takt und Spannung. Mit derselben Taste wechselst du zu einem anderen.

<p align="center"><img src="docs/demo-de.webp" width="200" alt="Die Taste: Antippen wählt das nächste Profil, der Kreis füllt sich, dann wird das Profil geladen und die Live-Werte erscheinen"></p>

<p align="center"><a href="../../releases/latest/download/GPU-Profile-Switch.streamDeckPlugin"><img src="docs/badges/download-streamdeck-de.svg" height="64" alt="Plugin für Stream Deck"></a></p>

*Eigenständiges Projekt, nicht von MSI oder Elgato und nicht von ihnen unterstützt. „MSI Afterburner“ steht hier nur, damit klar ist, womit es funktioniert. Ein MSI-Logo ist nicht enthalten.*

## So funktioniert es

| P3 aktiv, Live-Werte | P4 gewählt: weniger Takt | Boost gewählt: mehr Takt | Boost aktiv |
|:-:|:-:|:-:|:-:|
| <img src="docs/state-1-de.png" width="120" alt="P3 aktiv"> | <img src="docs/state-2-de.png" width="120" alt="P4 gewählt, roter Pfeil runter"> | <img src="docs/state-3-de.png" width="120" alt="P1 gewählt, grüner Pfeil hoch"> | <img src="docs/state-4-de.png" width="120" alt="P1 aktiv, Flieger, Kreis und Nummer rot"> |

- **Antippen** wählt das nächste gespeicherte Profil. Umgeschaltet wird noch nichts: Die Nummer ist grau, der weiße Kreis füllt sich.
- **Pfeil:** Beim Auswählen steht ein Pfeil an der Stelle des Fliegers. Grün nach oben heißt mehr Takt als beim Profil, das gerade noch zu sehen war, rot nach unten weniger. Der Flieger kommt zurück, sobald das Profil geladen ist oder nichts mehr ausgewählt ist. Ist der Takt gleich oder nicht lesbar, bleibt der Flieger stehen.
- **Nochmal antippen**, solange sich der Kreis füllt: Das nächste Profil ist gewählt. Die Ziffern rollen auf seinen Takt. Der Kreis bremst, läuft ein Stück zurück und dann weiter, du hast nach dem letzten Tippen also immer die volle Zeit.
- **Rücklauf langsamer:** Damit stellst du ein, wie schnell der Kreis zurückläuft, vom Fülltempo (0 %) bis zu gar nicht mehr (100 %). Dann bleibt der Kreis beim nächsten Druck stehen und füllt sich von dort zu Ende. Voll ist er immer genau eine Füllzeit nach deinem letzten Druck. Vorgabe sind 25 %.
- **Kreis voll** (3 Sekunden, einstellbar von 1 bis 10): Das Profil wird geladen, genau einmal.
- **Wieder beim aktiven Profil:** Der Kreis bleibt stehen, wird dunkel und verschwindet, es wird nichts umgeschaltet.
- **Flieger, Kreis und Nummer rot:** Dein Boost-Profil liegt auf der Karte. Solange es nur ausgewählt ist, ist seine Nummer rötlich grau. Welches Profil das ist, legst du in den Einstellungen der Taste fest.
- **MHz oder Prozent:** Ein Schalter in den Einstellungen zeigt den Takt in Prozent vom Originaltakt, den du einträgst. Das ist nur der Takt, nicht die Leistung in Spielen.
- **Namen:** Gib jedem Profil in den Einstellungen einen Namen mit bis zu 12 Zeichen, zum Beispiel *Boost* oder *Leise*. Unter *Beim Durchtippen* wählst du, was du beim Auswählen siehst: Takt, Takt und Volt oder den Namen.
- **Wertevorschau:** Ist das Profil geladen, zeigt die Taste das, was du noch nicht gesehen hast. Hast du nach Namen ausgewählt, kommt erst der Takt, dann die Volt, dann beides zusammen. Hast du nach Takt ausgewählt, kommt kurz der Name und dann die Werte. Ist sie aus, stehen die Werte sofort da. Dafür braucht das Profil einen Namen.
- Leere Profile werden übersprungen.
- **Takt und Spannung:** Beim Auswählen steht groß der Maximaltakt aus dem gewählten Profil. Mit *Takt und Volt* unter *Beim Durchtippen* siehst du auch die Spannung. Schaltest du *Volt* aus, zeigt die Taste überall nur den Takt. Sobald das Profil auf der Karte liegt, kommen die echten Messwerte. Willst du dort lieber auch die gespeicherten Maximalwerte sehen, wähl in den Einstellungen unter *Aktives Profil* **Maximalwerte**. Eigene Werte, die zu keinem Profil passen, zeigen immer Messwerte. Sind die gespeicherten Werte nicht sicher lesbar, steht dort „–“.

Nach dem Umschalten prüft die Taste die Karte. Kommt das Profil nicht an, zeigt sie wieder das echte und kurz eine Meldung. Eine Auswahl verfällt, wenn das Profil anderswo gewechselt wird, die Taste vom Bildschirm verschwindet oder der PC gesperrt wird.

## Einrichten

Du brauchst Windows 10 oder 11, Stream Deck ab 6.9 und MSI Afterburner mit mindestens zwei gespeicherten Profilen. Afterburner muss im Hintergrund laufen.

1. Lade das Plugin über den Knopf oben herunter und doppelklick es. Zieh dann **GPU-Profil** auf eine Taste. Die Anzeige geht sofort.
2. Klick in den Einstellungen der Taste auf **Einmal einrichten** und bestätige die Windows-Abfrage.

**Warum die Abfrage?** Afterburner braucht Adminrechte, um ein Profil zu laden. Ohne das Einrichten würde Windows bei jedem Tippen fragen. Dabei entstehen fünf Windows-Aufgaben (`GPU Profile Switch\Afterburner Profile 1` bis `5`). Jede kann nur eines: die installierte `MSIAfterburner.exe` mit `-Profile1` bis `-Profile5` starten. Sie haben keinen Zeitplan, und nur Administratoren können sie ändern. Das geht nur, wenn Afterburner unter *Programme* liegt. **Entfernen** löscht sie wieder. Mach das, bevor du das Plugin deinstallierst.

**Keine Spannung?** Schalte in Afterburner unter *Einstellungen → Allgemein* die Spannungsüberwachung frei.

## Welches Profil ist aktiv?

Afterburner speichert das nirgends. Das Plugin vergleicht deshalb die Einstellungen auf der Karte (Kurve, Power-Limit, Speicher, Temperaturgrenze, Spannung) mit deinen gespeicherten Profilen, einmal pro Sekunde und nur bei sichtbarer Taste. So bemerkt es auch Änderungen in Afterburner selbst.

- Eigene Werte, die zu keinem Profil passen, erscheinen als **P–**.
- Zwei gleiche Profile lassen sich nicht unterscheiden. Gezeigt wird das zuletzt gewählte.
- Bei mehreren Grafikkarten gilt die in Afterburner ausgewählte.

**Bisher getestet:** ein PC mit einer NVIDIA-Karte der RTX-30-Reihe. AMD-Karten und Karten ohne Spannungskurve sind im Code vorgesehen, aber nicht getestet.

## Datenschutz

Kein Internet, kein Konto, keine Protokolldatei. Das Plugin spricht nur mit der Stream-Deck-App auf demselben PC.

## Selbst bauen

`pwsh -NoProfile -File Bauen.ps1` übersetzt mit dem C#-Compiler von Windows, führt die Tests aus und erstellt `build\de.hendrik4k.gpuprofile.streamDeckPlugin`. `python tests\pictures.py` zeichnet die Bilder dieser Seite mit erfundenen Werten. `python tests\fake_streamdeck.py` prüft das fertige Plugin an einem nachgestellten Stream Deck und schaltet dabei nie ein Profil um.

Ein anderes Programm auf dem PC kann Anzeige und Umschalten übernehmen: [Host-Schnittstelle](docs/host-interface.md) (englisch).

## Lizenz

Privat kostenlos nutzbar. Weitergeben, Verkaufen und Kopieren sind nicht erlaubt, siehe [LICENSE.md](LICENSE.md).

MSI und MSI Afterburner sind Marken der Micro-Star INT'L CO., LTD., Stream Deck und Elgato von Corsair. Dieses Projekt ist mit keiner der Firmen verbunden.
