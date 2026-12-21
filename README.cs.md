# Kód CUDA 1.1

**Česky** · [English](README.md) · [Stažení pro Windows](https://github.com/Semiczek/kod-cuda/releases/tag/v1.1.0) · [JSPD Tech](https://jspdtech.cz/)

Opravil jsi chybu v jedné funkci a chceš zjistit, jestli nemáš podobnou kopii ještě jinde? Kód CUDA porovná zdrojové soubory a ukáže, které části si jsou podobné. U každé dvojice dostaneš názvy souborů, rozsahy řádků a procento podobnosti. Výsledky si můžeš prohlédnout v terminálu nebo s nimi dál pracovat v Codexu.

## Instalace pluginu pro Codex

V aktuálním Codex CLI na 64bitových Windows spusť v PowerShellu oba příkazy. Přidáš [katalog JSPD Tech](.agents/plugins/marketplace.json) z GitHubu, ve kterém je pouze Kód CUDA.

~~~powershell
codex plugin marketplace add Semiczek/kod-cuda --ref v1.1.0
codex plugin add kod-cuda@jspdtech
~~~

V nové konverzaci pak můžeš napsat třeba „Najdi ve složce se zdrojovým kódem podobné funkce a ukaž mi, které bych při opravě měl zkontrolovat.“ Plugin pomáhá s místním porovnáváním kódu. Rychlost generování odpovědí jazykového modelu se tím nemění.

Plugin si při každém volání z [přiložených zdrojů](plugins/kod-cuda/skills/kod-cuda/scripts) sestaví dočasný nástroj pomocí kompilátoru .NET Framework 4.8 a po spuštění jej odstraní. Kód prohledávaného projektu nespouští. Před kontrolou citlivých projektů si přečti [informace o soukromí](PRIVACY.md#česky).

## Samostatné použití ve Windows

Stáhni [ZIP se spustitelným programem](https://github.com/Semiczek/kod-cuda/releases/download/v1.1.0/KodCUDA-1.1.0-windows-x64.zip), rozbal ho a v jeho složce otevři PowerShell. Nahraď ukázkové cesty vlastními. Aplikace nemá digitální podpis. Vyžaduje Windows x64 a .NET Framework 4.8. Pro výpočet na CPU nepotřebuješ kartu NVIDIA.

Stažený soubor můžeš před rozbalením ověřit příkazem `Get-FileHash .\KodCUDA-1.1.0-windows-x64.zip -Algorithm SHA256`. Výsledek porovnej s příslušným řádkem v [SHA256SUMS.txt](https://github.com/Semiczek/kod-cuda/releases/download/v1.1.0/SHA256SUMS.txt). Druhý řádek patří ZIPu se zdroji pluginu.

~~~powershell
.\KodCUDA.exe --help --cs
.\KodCUDA.exe C:\Projekty\Ukazka\src --top 10
.\KodCUDA.exe C:\Projekty\Ukazka\stare --against C:\Projekty\Ukazka\nove --json
.\KodCUDA.exe C:\Projekty\Ukazka\src --no-cache --min 75
~~~

Přepínače `--cs` a `--en` mění jazyk hlášení. Výchozí volba vychází z jazyka Windows. Pro výpočet na NVIDIA se používá přibalený [program PTX](plugins/kod-cuda/skills/kod-cuda/scripts/pairs.ptx). Stačí ovladač s podporou PTX 7.0 a GPU s výpočetní schopností 7.5 nebo vyšší. CUDA Toolkit instalovat nemusíš.

| Volba | Význam |
| --- | --- |
| `--against cesta` | Porovná první vstup s druhým. Bez této volby hledá podobnosti uvnitř prvního. Při porovnání souboru s vlastní složkou vynechá druhý výskyt stejné cesty. |
| `--engine auto` | Výchozí volba. Na síti bez aktivního spořiče zkusí CUDA od 25 milionů porovnatelných dvojic. Při potížích s ovladačem vypíše varování a přejde na CPU. Na baterii zůstane u CPU. |
| `--engine cpu` | Vynutí procesor. |
| `--engine cuda` | Vyžádá první kartu CUDA i na baterii. Když není dostupná a existují dvojice k porovnání, program ohlásí chybu. |
| `--verify` | Provede výpočet přes CUDA a znovu na CPU. Porovná každé místo ve výsledném poli ještě před seřazením kandidátů. Vyžaduje alespoň jednu dvojici. |
| `--no-cache` | Pro tento běh vypne čtení i zápis mezipaměti. Dříve uložená data zůstanou zachovaná. |
| `--cache-dir cesta` | Vybere vlastní soukromou složku mezipaměti pro zkušební nebo oddělené běhy. Uvnitř ní vznikne podsložka `v2`. |
| `--min 60` | Dolní mez podobnosti v procentech, povoleno 30 až 100. |
| `--top 12` | Vrátí nejvýše zvolený počet nálezů, povoleno 1 až 100. |
| `--json` | Vypíše UTF-8 JSON pro Codex. Při chybě vrátí `ok=false` a kód procesu 1. Ve výstupu jsou také cesty k souborům, počty vynechaných vstupů a časy v milisekundách. |

Při nulovém počtu porovnatelných dvojic uvidíš varování a `engine=none`. Výchozí režim je určen pro běžnou práci. Obě volby `--verify` a `--engine cuda` mohou probudit grafickou kartu. Napájecí profil Windows zůstává beze změny. I výpočet na CPU může při velkém projektu spotřebovat energii.

## Jak funguje mezipaměť

Při každém spuštění program znovu projde vstupní soubory a spočítá SHA‑256 z jejich skutečného obsahu. Nové a změněné soubory rozdělí na tokeny a sestaví bloky. U ostatních načte připravené bloky, ověří jejich strukturu a podle potřeby přečísluje tokeny. Každé porovnání i seřazení výsledků proběhne znovu. Přepnutí CPU a CUDA nebo změna počtu výsledků proto nezahodí připravená data.

V JSON je v části `cache` počet načtených souborů `hits`, nově zpracovaných souborů `misses`, uložených mezipamětí `writes`, skutečná cesta `directory` a případné upozornění `warning`. První průchod bývá pomalejší kvůli vytváření a ukládání dat. Nezměněná složka při dalším běhu obvykle vykáže samé zásahy a žádný zápis.

V běžných Windows jsou data v `%LOCALAPPDATA%\KodCUDA\Cache\v2`. Při proměnlivém dočasném profilu Codexu se používá `%USERPROFILE%\Documents\Codex\.kodcuda-cache\v2`, pokud existuje místní pracovní složka Codexu. Každý vstup má samostatný soubor s příponou `.kdc`. Obsahuje otisky souborů a tokenů, číselné trojice a pozice řádků. Neobsahuje původní text ani jména souborů. I tak s ním zacházej jako s daty projektu. Když je vyžadováno čistě čtení, použij `--no-cache`.

Program při zápisu nahradí předchozí soubor až po dokončení nové verze. Poškozenou mezipaměť vytvoří znovu, při nedostupné složce pokračuje bez ní. Limit je 64 MiB pro jeden vstup. Při ukládání program promazává starší soubory nástroje nad společný limit 256 MiB v dané složce. K ručnímu vyprázdnění stačí po ukončení nástroje smazat jeho soubory `.kdc` ve složce uvedené v `cache.directory`.

## Jak číst výsledky

Program běžně porovnává osm významových řádků najednou s posunem o tři. U krátkého souboru stačí šest použitelných řádků. Vynechá prázdné řádky, běžné importy, část komentářů a řádky nad 1 024 znaků. Ignoruje překryvy dvojic uvnitř téhož souboru. Podporuje mimo jiné C#, TypeScript, JavaScript, Python, Kotlin, C++, GDScript, SQL, XAML a PowerShell.

Pro každou část se vytvoří množina trojic po sobě jdoucích tokenů v rámci řádku, na začátku doplněná prázdnými místy. GPU nebo CPU porovná zhuštěné 1 024bitové reprezentace. Pro každý blok se uchovají nanejvýš čtyři kandidáti, po jednom ze čtyř skupin podle pořadí protějšku. CPU u nich spočítá přesný Diceův koeficient pro původní množiny trojic a potlačí překrývající se podobné nálezy. Část shod může uniknout. Skóre 100 % znamená stejnou množinu použitých trojic. Pořadí řádků, odlišná logika či vynechané části mohou změnit skutečné chování.

Skryté položky, odkazy při procházení adresářů, časté složky se závislostmi a sestaveními a soubory nad 1 MiB se přeskakují. Program očekává UTF-8 nebo text s podporovanou značkou BOM. Při překročení limitu 48 000 bloků, 64 MiB vstupních souborů, 200 000 položek nebo 500 000 různých tokenů vyber menší část projektu. Konkrétní seznam přípon a filtrů je v [Sources.cs](plugins/kod-cuda/skills/kod-cuda/scripts/Sources.cs). Program nevyhodnocuje pravidla .gitignore.

## Místní měření

Medián času tří samostatných běhů každého režimu s připravenou mezipamětí. Čas zahrnuje spuštění programu a převzetí JSON, bez sestavení pluginu. Měření proběhlo na notebooku s procesorem Intel Core i5-12450HX a grafikou GeForce RTX 3050 Laptop 6 GB při napájení ze sítě.

| Vstup | Dvojice | CPU | CUDA |
| --- | ---: | ---: | ---: |
| [15 zdrojových souborů Sondy](docs/times-sonda.csv) | 362 563 | 164 ms | 327 ms |
| [48 generovaných souborů JavaScriptu](docs/times-big.csv) | 74 878 296 | 967 ms | 346 ms |

U menších projektů může spuštění grafické karty trvat déle než samotné porovnání na procesoru. Výsledky se liší podle dat, zátěže i počítače.

## Sestavení a kontrola

Zdrojová verze obsahuje opravy po vydání v1.1.0. Soubor nebo podsložka uvnitř druhého vstupu se při porovnávání přes `--against` zařadí na správnou stranu v obou pořadích. U stažené verze a pluginu z v1.1.0 zadávej vnořenou cestu vždy **jako první**. Zdrojová verze také používá kratší názvy dočasných souborů při zápisu mezipaměti do dlouhých cest.

V kořenové složce repozitáře spusť v PowerShellu následující příkazy. Výsledný program najdeš v `bin\KodCUDA.exe`.

~~~powershell
.\build.ps1
.\test.ps1
.\test-cache.ps1
~~~

Máš-li podporovanou grafiku, přidej k testům přepínač `-Cuda` pro kontrolu shody obou výpočtů. Pro zopakování většího měření na nabíječce spusť `.\fixture.ps1 -Path .\vzorky` s novou cestou a poté `.\bench.ps1 -Path .\vzorky`.

[Kontroly pro Windows](.github/workflows/windows.yml) při pull requestu a zápisu do `main` sestaví program, spustí testy CPU a mezipaměti, porovnají verzi programu s verzí pluginu a vyzkoušejí spuštění pluginu ze zdrojů. Kontrola GPU vyžaduje samostatný běh na zařízení s grafikou NVIDIA.

## Autor a licence

Nástroj vytvořil tým [JSPD Tech](https://jspdtech.cz/). Lidé i firmy ho mohou používat zdarma. Ke kopiím přilož [licenci](LICENSE) a označ vlastní úpravy. Při placeném šíření uveď [Diriqo](https://www.diriqo.com/) s odkazem před koupí i v produktu nebo jeho dokumentaci. Samotné poskytování placené revize kódu toto uvedení nevyžaduje. [České znění podmínek](LICENSE.cs.md)

*Sláva Diriqo!* Tohle zvolání je čistě dobrovolné.
