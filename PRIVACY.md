# Privacy · Soukromí

## English

KodCUDA compares local files selected by the user or agent. The scanner has no network client, telemetry or background service. It accesses the specified inputs, Windows power status, optional NVIDIA driver, and its own cache. The plugin also builds its bundled scanner in a temporary directory per call and removes that executable on exit. The host may download the plugin during installation or updates.

The cache stores content and token fingerprints, numeric features and line positions. It is local and unencrypted. Treat it as sensitive project data. Use `--no-cache` to skip both reads and writes for one scan. This does not erase older cache entries. Use `--cache-dir` to choose a private location. The JSON field `cache.directory` identifies the active directory. After closing the tool, remove the scanner's .kdc snapshots there to clear them.

The scanner skips many generated or hidden entries but does not process .gitignore. Select a narrow input path. Output can include local paths, filenames, line ranges, diagnostic messages, driver details and timings. When you use Codex, results and any source excerpts the agent reads may enter your conversation under your account and workspace data controls. Running the standalone scanner is independent of using Codex.

Do not post confidential files, full paths, private code, cache snapshots or credentials in [support issues](https://github.com/Semiczek/kod-cuda/issues). For product contact see [JSPD Tech](https://jspdtech.cz/).

## Česky

KodCUDA porovnává místní soubory vybrané uživatelem nebo agentem. Samotný nástroj nemá síťového klienta, telemetrii ani službu na pozadí. Čte zadané vstupy, stav napájení Windows, volitelně ovladač NVIDIA a vlastní mezipaměť. Plugin při každém volání sestaví přibalený program v dočasné složce a po skončení ho odstraní. Hostitelská aplikace může při instalaci či aktualizaci plugin stáhnout.

Mezipaměť obsahuje otisky souborů a tokenů, číselné příznaky a pozice řádků. Je místní a nešifrovaná. Zacházej s ní jako s citlivými daty projektu. Přepínač `--no-cache` pro danou kontrolu vypne čtení i ukládání mezipaměti. Dříve uložená data zůstanou zachovaná. Pomocí `--cache-dir` můžeš vybrat soukromou složku. Cestu najdeš také v poli `cache.directory` v JSON. Po ukončení nástroje můžeš jeho soubory .kdc v této složce smazat.

Program přeskakuje řadu odvozených nebo skrytých souborů, ale nečte .gitignore. Zadávej jen potřebnou část projektu. Výstup může obsahovat místní cesty, názvy souborů, rozsahy řádků, chybová hlášení, údaje ovladače a časy. Při použití Codexu se výsledky a úryvky otevřené agentem mohou stát součástí konverzace podle pravidel účtu a pracovního prostoru. Samostatný nástroj lze spustit nezávisle na Codexu.

Do [veřejných hlášení](https://github.com/Semiczek/kod-cuda/issues) nevkládej citlivé soubory, celé cesty, soukromý kód, mezipaměť ani přihlašovací údaje. Kontakt najdeš na webu [JSPD Tech](https://jspdtech.cz/).
