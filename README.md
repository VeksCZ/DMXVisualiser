# DMX Visualiser

[Čeština](#čeština) · [English](#english)

---

## Čeština

3D vizualizér DMX světel pro **SoundSwitch**. Přijímá Art-Net přímo ze SoundSwitche a v reálném čase ukazuje, co dělají světla – bez nutnosti mít rig zapojený. Hodí se na přípravu show doma, ladění scén a kontrolu patche.

### Funkce
- **Art-Net přímo ze SoundSwitche** – aplikace se v SoundSwitchi objeví jako Art-Net zařízení *DJ Visualizer*.
- **sACN (E1.31)** – přijímá i sACN (UDP 5568, unicast i multicast k universům z patche); universa 1–32768, kontrola pořadí paketů a priorit.
- **Windows aplikace** – virtuální sál s DJ stolem, několik pohledů kamery, demo režim bez SoundSwitche, mlha z hazeru.
- **Seznam světel** – adresy, režimy, zobrazení/skrytí jednotlivých světel, detail kanálů.
- **Kalibrace pohyblivých hlav** – pan/tilt offset, invertování, jedním klikem „současná pozice = střed parketu“ (SS Stage Center).
- **Test světla a kontrola patche** – tlačítko „Test světla“ zablikne vybraným světlem podle uloženého patche (ověří adresu bez SoundSwitche); upozornění na překryv adres a na universe, kam nic nechodí.
- **Zmrazení scény (F10), hold při výpadku dat** – zastaví čas i vstup dat pro screenshot; při krátkém výpadku Wi-Fi světla drží poslední stav a plynule zhasnou (nastavitelné). Klávesy F5–F9 pro demo, haze a světlo v sále.
- **Předvolby sestav** – „Moje“ a „Kolega“ jdou načíst jedním tlačítkem.
- **Profily světel v JSON** – nové světlo přidáš souborem do složky `Profiles`, bez nového buildu. Popis formátu: [Docs/PROFILES.md](Docs/PROFILES.md).
- **Sestava jako soubor** – export / import celé sestavy (světla, adresy, kalibrace, umístění, vlastní profily) pro kolegu nebo jiný počítač.
- **Libovolný počet světel** – přidávání, odebírání a řazení v seznamu, vlastní umístění každého světla ve scéně.
- **Obraz do VirtualDJ, OBS a dalších (Spout)** – *Nastavení → Obecné*: okno dál ukazuje celý program a do VirtualDJ jde zmenšený obraz (640×360, 960×540 nebo 1280×720), buď stejný jako okno, nebo z vybrané předvolby kamery. Kreslí se jen tehdy, když ho VirtualDJ opravdu ukazuje. Minimalizované okno kreslí jen obraz pro VirtualDJ, s nižší prioritou, aby grafika zůstala VirtualDJ. Přijímač je přibalený: v nastavení stačí kliknout na *Přidat do VirtualDJ* (nic se nestahuje) a ve VirtualDJ zapnout video efekt *DMXVisualiserVDJ*. Na pořadí spouštění nezáleží. Když vizualizér neběží, VirtualDJ ho spustí sám, schovaný jako ikona v oznamovací oblasti; okno otevře kliknutí na ikonu nebo běžné spuštění programu. Pokud ho neotevřeš, zavře se spolu s VirtualDJ. OBS, Resolume a další najdou obraz jako běžný zdroj Spout.
- **Automatické aktualizace** – Windows verze si sama stáhne nové vydání z GitHubu.
- **Meta Quest 3** – nativní VR aplikace: menu v brýlích, ovladače, pohyb pákami a teleport, volitelně passthrough a naskenovaná místnost s umístěním DJ stolu.

### Podporovaná světla
| Světlo | Režim |
|---|---|
| Chauvet GigBar Move ILS (EU) | 52ch |
| ADJ Pocket Pro | 13ch |
| Battery Par (uplight) | 10ch |
| Pixel Tube 360 | 12ch / 40ch (8 px) |
| Hurricane Haze 1DX / 4D | 1ch / 2ch |
| Light4Me Black Par 30x3W | 9ch |
| BeamZ DerbyStrobe | 6ch |
| BeamZ MHL820 Double Helix | 18ch |
| Chauvet GigBAR 2 | 23ch |
| Light4Me Kula LED Flower | 8ch |
| SHEHDS Flat Par 7x18W | 9ch |
| Martin THRILL Vertical Fogger | 8ch |

Rozložení kanálů odpovídá profilům v knihovně SoundSwitche. Další světla jde přidat vlastním profilem (viz [Docs/PROFILES.md](Docs/PROFILES.md)).

### Instalace
**Windows:** stáhni `DMXVisualiser-vX.Y.Z-win64.zip` z [Releases](../../releases), rozbal a spusť `DMXVisualiser.exe`. Aplikace je portable – nastavení (`settings.json`), vlastní profily (`Profiles`) a sestavy (`Rigs`) jsou v její složce; složku přenášej celou, samotné exe nefunguje. PC musí být ve stejné síti jako SoundSwitch (nebo na stejném PC).

**Quest 3:** zapni na Questu vývojářský režim a nainstaluj APK z [Releases](../../releases):
```
adb install -r -g DMXVisualiser-vX.Y.Z-quest3.apk
```
Quest musí být na stejné Wi-Fi jako počítač se SoundSwitchem. Menu otevřeš levým tlačítkem ≡.

### Sestavení ze zdrojáků
Unity 6000.3.9f1 (URP). Build přes menu *Tools → Visualizer* nebo z příkazové řádky:
```
Unity.exe -batchmode -quit -projectPath . -buildTarget Win64 -executeMethod BuildVisualizer.Build
Unity.exe -batchmode -quit -projectPath . -buildTarget Android -executeMethod BuildQuest.BuildAndInstall
```

Unit testy (bez Unity – síťová vrstva, lokalizace, vestavěné profily): `dotnet test Tools/Tests/Unit/Tools.Tests.csproj`. Běží i v GitHub Actions.

---

## English

A 3D DMX lighting visualiser for **SoundSwitch**. It receives Art-Net straight from SoundSwitch and shows in real time what your lights are doing – no rig needed. Useful for preparing shows at home, tuning scenes and checking your patch.

### Features
- **Art-Net directly from SoundSwitch** – the app shows up in SoundSwitch as the Art-Net device *DJ Visualizer*.
- **sACN (E1.31)** – sACN is received too (UDP 5568, unicast and multicast for the universes used in the patch); universes 1–32768, packet-order and priority handling.
- **Windows app** – virtual hall with a DJ table, several camera views, demo mode without SoundSwitch, haze from the hazer.
- **Fixture list** – addresses, modes, show/hide per fixture, channel detail.
- **Moving head calibration** – pan/tilt offset, invert, one click "current position = dance floor centre" (SS Stage Center).
- **Fixture test and patch check** – the "Test fixture" button blinks the selected fixture using the applied patch (verifies the address without SoundSwitch); warnings for overlapping addresses and universes with no incoming data.
- **Freeze scene (F10), hold on data loss** – stops time and data input for screenshots; on a short Wi-Fi drop the lights hold their last look and fade out smoothly (configurable). F5–F9 for demo, haze and room light.
- **Rig presets** – "Mine" and "Colleague" load with a single button.
- **JSON fixture profiles** – add a new fixture by dropping a file into the `Profiles` folder, no rebuild needed. Format: [Docs/PROFILES.md](Docs/PROFILES.md).
- **Rig as a file** – export / import the whole rig (fixtures, addresses, calibration, placement, custom profiles) for a colleague or another PC.
- **Any number of fixtures** – add, remove and reorder fixtures, custom placement of each fixture in the scene.
- **Image for VirtualDJ, OBS and others (Spout)** – *Settings → General*: the window keeps showing the full program and VirtualDJ gets a smaller image (640×360, 960×540 or 1280×720), either the same as the window or from a chosen camera preset. It is drawn only while VirtualDJ actually shows it. A minimised window draws only the VirtualDJ image, with lower priority, leaving the GPU to VirtualDJ. The receiver is bundled: click *Add to VirtualDJ* in the settings (nothing is downloaded) and turn on the *DMXVisualiserVDJ* video effect in VirtualDJ. Start order does not matter. If the visualiser is not running, VirtualDJ starts it, hidden as a tray icon; click the icon or start the program as usual to open its window. If you never open it, it closes together with VirtualDJ. OBS, Resolume and others see it as a regular Spout source.
- **Automatic updates** – the Windows version downloads new releases from GitHub by itself.
- **Meta Quest 3** – native VR app: in-headset menu, controllers, stick locomotion and teleport, optional passthrough and scanned room with DJ table placement.

### Supported fixtures
| Fixture | Mode |
|---|---|
| Chauvet GigBar Move ILS (EU) | 52ch |
| ADJ Pocket Pro | 13ch |
| Battery Par (uplight) | 10ch |
| Pixel Tube 360 | 12ch / 40ch (8 px) |
| Hurricane Haze 1DX / 4D | 1ch / 2ch |
| Light4Me Black Par 30x3W | 9ch |
| BeamZ DerbyStrobe | 6ch |
| BeamZ MHL820 Double Helix | 18ch |
| Chauvet GigBAR 2 | 23ch |
| Light4Me Kula LED Flower | 8ch |
| SHEHDS Flat Par 7x18W | 9ch |
| Martin THRILL Vertical Fogger | 8ch |

Channel layouts follow the profiles in the SoundSwitch fixture library. More fixtures can be added with a custom profile (see [Docs/PROFILES.md](Docs/PROFILES.md)).

### Installation
**Windows:** download `DMXVisualiser-vX.Y.Z-win64.zip` from [Releases](../../releases), unzip and run `DMXVisualiser.exe`. The app is portable – settings (`settings.json`), custom profiles (`Profiles`) and rigs (`Rigs`) live in its folder; move the whole folder, the exe alone does not run. The PC must be on the same network as SoundSwitch (or the same PC).

**Quest 3:** enable developer mode on the Quest and install the APK from [Releases](../../releases):
```
adb install -r -g DMXVisualiser-vX.Y.Z-quest3.apk
```
The Quest must be on the same Wi-Fi as the SoundSwitch computer. Open the menu with the left ≡ button.

### Building from source
Unity 6000.3.9f1 (URP). Build via *Tools → Visualizer* or from the command line:
```
Unity.exe -batchmode -quit -projectPath . -buildTarget Win64 -executeMethod BuildVisualizer.Build
Unity.exe -batchmode -quit -projectPath . -buildTarget Android -executeMethod BuildQuest.BuildAndInstall
```

Unit tests (no Unity needed – network layer, localisation, built-in profiles): `dotnet test Tools/Tests/Unit/Tools.Tests.csproj`. They also run in GitHub Actions.
