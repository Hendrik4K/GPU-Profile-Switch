<p align="right"><a href="README.de.md"><img src="docs/flag-de.svg" height="22" alt="Deutsch" title="Deutsch"></a>&nbsp;<a href="README.md"><img src="docs/flag-gb.svg" height="22" alt="English" title="English"></a></p>

# <img src="docs/icon.png" height="40" alt=""> GPU Profile Switch – MSI Afterburner profiles on one Stream Deck key

See which saved profile is on your graphics card, its clock and its voltage, and step to another profile with one key.

<p align="center"><img src="docs/demo.webp" width="200" alt="The key: a press selects the next profile, the ring fills, then the profile is applied and the live values appear"></p>

<p align="center"><a href="../../releases/latest/download/GPU-Profile-Switch.streamDeckPlugin"><img src="docs/badges/download-streamdeck.svg" height="64" alt="Plugin for Stream Deck"></a></p>

*Independent project. Not made, endorsed or supported by MSI or Elgato. "MSI Afterburner" is only named to say what it works with. No MSI logo is included.*

## How it works

| P3 active, live values | P4 selected: lower clock | Boost selected: higher clock | Boost active |
|:-:|:-:|:-:|:-:|
| <img src="docs/state-1.png" width="120" alt="P3 active"> | <img src="docs/state-2.png" width="120" alt="P4 selected, red arrow down"> | <img src="docs/state-3.png" width="120" alt="P1 selected, green arrow up"> | <img src="docs/state-4.png" width="120" alt="P1 active, jet, ring and number red"> |

- **Press** to select the next saved profile. Nothing is switched yet: the number is grey and the white ring fills up.
- **Arrow:** while you choose, an arrow takes the place of the jet. Green and up means a higher clock than the profile shown just before, red and down a lower one. The jet comes back once the profile is applied or nothing is selected any more. If the clocks are the same or cannot be read, the jet stays.
- **Press again** while the ring fills: the next profile is selected. The digits roll to its clock. The ring brakes, runs back a little and then goes on, so you always have the full time after your last press.
- **Slower return:** set how fast the ring runs back, from the filling speed (0 %) down to no return at all (100 %). Then the ring stops when you press again and fills up from there. It is always full exactly one ring time after your last press. 25 % is the standard.
- **Ring full** (3 seconds, adjustable from 1 to 10): the profile is applied, exactly once.
- **Back at the active profile:** the ring stops and fades out where it is, nothing is switched.
- **Red jet, ring and number:** your boost profile is on the card. While it is only selected, its number is a reddish grey. You choose which profile that is in the key's settings.
- **MHz or percent:** a switch in the settings shows the clock in percent of the original clock you enter. That is only the clock, not the speed in games.
- **Names:** give each profile a name of up to 12 characters in the settings, for example *Boost* or *Quiet*. *While choosing* sets what you see while you press through the profiles: the clock, clock and voltage, or the name.
- **Value preview:** once the profile is applied, the key shows what you have not seen yet. If you chose by name, that is first the clock, then the voltage, then both together. If you chose by clock, it is the name for a moment and then the values. Switch it off and the values are there at once. It needs a name for the profile.
- Empty profiles are skipped.
- **Clock and voltage:** while you choose, the key shows the highest clock saved in the selected profile, large. Pick *Clock and voltage* under *While choosing* to see its voltage too. Switch off *Voltage* and the key only ever shows the clock. Once the profile is on the card, real readings take over. If you would rather see the saved maximum there too, choose **Saved maximum** under *Active profile* in the settings. Settings that match no profile always show real readings. If the saved values cannot be read for certain, the key shows "–".

After switching, the key checks the card. If the profile does not arrive, it shows the real one and a short message. A selection is dropped when the profile changes elsewhere, the key leaves the screen or the PC is locked.

## Setup

You need Windows 10 or 11, Stream Deck 6.9 or newer, and MSI Afterburner with at least two saved profiles, running in the background.

1. Download the plugin with the button above and double-click it. Then drag **GPU profile** onto a key. Reading works right away.
2. Click **Set up once** in the key's settings and confirm the Windows question.

**Why the question?** Afterburner needs admin rights to apply a profile. Without the setup, Windows would ask on every press. The setup creates five Windows tasks (`GPU Profile Switch\Afterburner Profile 1` to `5`). Each can do one thing: start the installed `MSIAfterburner.exe` with `-Profile1` to `-Profile5`. They have no schedule, and only administrators can change them. It works only if Afterburner is in *Program Files*. **Remove** deletes them again; do that before you uninstall the plugin.

**No voltage?** In Afterburner, turn on *Settings → General → Unlock voltage monitoring*.

## Which profile is active?

Afterburner does not store that anywhere. The plugin compares the settings on the card (curve, power limit, memory, temperature limit, voltage) with your saved profiles once a second while the key is visible. So it also notices changes made in Afterburner itself.

- Own values that match no profile are shown as **P–**.
- Two identical profiles cannot be told apart. The one you chose last is shown.
- With several graphics cards, it reads the one selected in Afterburner.

**Tested so far:** one PC with one NVIDIA card of the RTX 30 series. AMD cards and cards without a voltage curve are supported in the code but not tested.

## Privacy

No internet, no account, no log file. The plugin only talks to the Stream Deck app on the same PC.

## Build

`pwsh -NoProfile -File Bauen.ps1` compiles with the C# compiler that ships with Windows, runs the tests and creates `build\de.hendrik4k.gpuprofile.streamDeckPlugin`. `python tests\pictures.py` draws the pictures on this page with made-up values. `python tests\fake_streamdeck.py` runs the finished plugin against a made-up Stream Deck and never switches a profile.

Another program on the PC can take over reading and switching: [host interface](docs/host-interface.md).

## License

Free for personal use. Redistribution, resale and copies are not allowed, see [LICENSE.md](LICENSE.md).

MSI and MSI Afterburner are trademarks of Micro-Star INT'L CO., LTD., Stream Deck and Elgato of Corsair. This project is not affiliated with any of these companies.
