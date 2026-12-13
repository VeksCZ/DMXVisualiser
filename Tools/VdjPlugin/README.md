# Přijímač obrazu pro VirtualDJ

Video efekt pro VirtualDJ 8 (64 bit), který ukazuje obraz posílaný DMX Visualiserem přes Spout.

- Zná jméno vysílače „DMX Visualiser“, nepotřebuje SpoutPanel ani jinou instalaci.
- Na pořadí spouštění nezáleží. Bez vysílače nic nekreslí a hledá ho dvakrát za vteřinu. Po zavření nebo pádu vizualizéru se do 3 s odpojí.
- Ve vykreslovacím vlákně VirtualDJ nikdy nečeká. Zámek textury zkouší bez čekání a kopíruje jen nové snímky.

Sestavení: `build.cmd`, potřebuje Visual Studio (nebo Build Tools) s C++ x64. Hotová knihovna se zkopíruje do `Assets/StreamingAssets/VirtualDJ`. Odtud ji vizualizér v *Nastavení → Obecné* nainstaluje do `%LOCALAPPDATA%\VirtualDJ\Plugins64\Visualisations`.

Hlavičky v `sdk/` jsou VirtualDJ Plugin SDK (© Atomix Productions), převzaté z projektu [SpoutVDJ](https://github.com/leadedge/SpoutVDJ). Kód přijímače je vlastní a čte jen veřejný formát sdílené paměti Spoutu.
