# UAI.ZeroVP – REST API pro správu úkolů

**Jazyk:** [English](README.md) | **Čeština**

Ukázkové REST API pro správu úkolů (ToDo), vytvořené v .NET 10 jako výukový projekt. Řešení demonstruje vrstvenou architekturu, HTTP endpointy, automatizované testy, perzistentní JSON úložiště, řízení souběžnosti a provoz více instancí API na jednom počítači.

## Struktura repozitáře

```text
UAI.ZeroVP.sln                  Soubor řešení
src/
├── UAI.ZeroVP.DTO/             API kontrakty: Requests/, Responses/, Enums/, Validation/
├── UAI.ZeroVP.Data/            Entity a implementace repository
└── UAI.ZeroVP.API/             ASP.NET Core API, controllery, mapování a MCP
tests/                          xUnit testy
docs/                           Technická dokumentace
scripts/                        Lokální integrační testovací skripty
.claude/                        AI agenti, skills a konfigurace workflow
.github/                        Konfigurace CI v GitHub Actions
Dockerfile                      Vícefázové sestavení API kontejneru
docker-compose.yml              Tři API instance se sdíleným úložištěm
SOUL.md                         Pravidla repozitáře a hranice činnosti AI agentů
README.md                       Anglická dokumentace projektu
README.cs.md                    Česká dokumentace projektu
```

Řešení obsahuje tři hlavní projekty:

| Projekt | Odpovědnost | Závislosti |
| --- | --- | --- |
| `UAI.ZeroVP.DTO` | DTO požadavků a odpovědí, validace, výčet priorit | žádné |
| `UAI.ZeroVP.Data` | `TodoItem`, `ITodoRepository`, paměťové a JSON úložiště | DTO |
| `UAI.ZeroVP.API` | HTTP endpointy, mapování, dependency injection a middleware | DTO, Data |

Kontrolery závisejí na rozhraní `ITodoRepository`, nikoliv na konkrétní implementaci úložiště.

## Architektura

Aplikace využívá vrstvenou architekturu, která odděluje veřejné
datové kontrakty, datové úložiště a aplikační logiku HTTP.

REST controllery a MCP nástroje využívají abstrakci `ITodoRepository`.
Konkrétní implementace repository je vybírána prostřednictvím
dependency injection podle prostředí aplikace.

Diagramy vrstev, zpracování požadavků, synchronizaci úložiště,
optimistické řízení souběhu, nasazení pomocí Dockeru, testování,
CI a vývojové workflow s využitím AI popisuje
[přehled architektury](docs/architecture.md).

## Požadavky a lokální spuštění

- .NET 10 SDK
- PowerShell pro příklady ve Windows a volitelný integrační test dvou procesů
- Zapisovatelný adresář pro perzistentní JSON data
- Docker Engine nebo Docker Desktop s Docker Compose v2 nebo novějším pro nasazení v kontejnerech

Sestavení a spuštění z kořenového adresáře repozitáře:

```powershell
dotnet build UAI.ZeroVP.sln --configuration Release
dotnet run --project src/UAI.ZeroVP.API
```

Projektový HTTP launch profil používá adresu **http://localhost:5258**. Jiné konfigurace spuštění mohou používat odlišné adresy. Kořenová cesta `/` přesměruje na Swagger UI, pokud je zapnuté, jinak na `/api/todos`.

## Úložiště dat

API obsahuje dvě implementace rozhraní `ITodoRepository`:

| Implementace | Kdy se používá | Perzistence | Sdílení mezi procesy |
| --- | --- | --- | --- |
| `JsonFileTodoRepository` | Běžná prostředí aplikace | JSON soubor | Ano, při stejné cestě k souboru |
| `InMemoryTodoRepository` | Prostředí `LoadTest` | Pouze operační paměť | Ne |

### Perzistentní JSON úložiště

Běžně spuštěná aplikace standardně používá `JsonFileTodoRepository`. Sekce `TodoStorage` určuje cestu k souboru a vkládání ukázkových úkolů. Aktuální konfigurace používá `data/todos.json` a při inicializaci nového úložiště povoluje ukázková data.

Konfiguraci lze přepsat proměnnými prostředí, například v PowerShellu:

```powershell
$env:TodoStorage__FilePath = "C:\Temp\ZeroVP\todos.json"
$env:TodoStorage__SeedSampleData = "false"
```

Všechny procesy API, které sdílejí úložiště, musí používat **stejnou absolutní cestu k souboru**. Relativní cesta závisí na pracovním adresáři procesu a pro multi-instance provoz není vhodná.

JSON repozitář používá meziprocesový zamykací soubor, před operacemi načítá aktuální obsah a změny zapisuje přes dočasný soubor s následným nahrazením. Úložiště se načte a zvaliduje jednou při startu aplikace hostovanou službou `JsonStorageStartupCheck`: nezapisovatelný datový adresář nebo neplatný `todos.json` aplikaci zastaví s kritickou zprávou v logu, místo aby selhal až první požadavek. Neplatný soubor se nikdy automaticky nepřepíše, nenahradí ani nezálohuje.

Pro zachování dat po nahrazení Docker kontejneru je potřeba správně nastavený svazek (volume) nebo bind mount. Více kontejnerů musí mít vhodný přístup ke stejnému úložišti a souborovému zamykání.

### Paměťové úložiště

Prostředí `LoadTest` používá `InMemoryTodoRepository` pro výkonnostní HTTP testy. Data zanikají s procesem. **Pro demonstraci sdíleného JSON úložiště nepoužívej prostředí `LoadTest`.**

## API endpointy

| Metoda | Cesta | Popis |
| --- | --- | --- |
| `GET` | `/api/todos` | Seznam úkolů; volitelné filtry `?isCompleted=true` nebo `false` a `?userId=` |
| `GET` | `/api/todos/{id}` | Detail úkolu |
| `POST` | `/api/todos` | Vytvoření úkolu (`201 Created`, hlavička `Location`) |
| `POST` | `/api/todos/repeat` | Vytvoření týdenní řady samostatných úkolů |
| `PUT` | `/api/todos/{id}` | Úplná aktualizace včetně očekávané verze |
| `POST` | `/api/todos/{id}/complete` | Označení úkolu za dokončený |
| `DELETE` | `/api/todos/{id}` | Smazání úkolu (`204 No Content`) |
| `GET` | `/api/info` | Informace o instanci: unikátní `instanceId`, verze API (`Api:Version`, výchozí `v1`) a doba běhu od startu aplikace |
| `GET` | `/health` | Kontrola zdraví API |
| `GET` | `/swagger` | Interaktivní Swagger UI, pokud je povoleno |
| `GET` | `/openapi/v1.json` | Strojově čitelný popis OpenAPI, pokud je povoleno |

Chybové odpovědi používají standardní ASP.NET Core `ProblemDetails`.

`POST /api/todos/repeat` přijímá název, volitelný popis, povinné `userId`, prioritu, UTC termín `firstDueAtUtc` a `repeatCount` (1–52 dalších týdenních opakování). Každý výskyt má své ID.

### Identifikace uživatele

Každý úkol musí mít neprázdné pole `userId` ve formátu GUID v těle `POST /api/todos`, `POST /api/todos/repeat` a `PUT /api/todos/{id}`. Jde o jednoduchý štítek, ne o autentizaci. Chybějící, chybně zapsaná nebo prázdná (`00000000-0000-0000-0000-000000000000`) hodnota vrátí HTTP 400. `GET /api/todos?userId=3f2a8c1e-5b7d-4e9a-8c2f-1d6b9e0a7c45` vrátí jen úkoly daného uživatele („Moje úkoly“) a lze ho kombinovat s `isCompleted`. Podrobnosti popisuje [dokumentace OpenAPI](docs/OpenAPI.md) (v angličtině).

Stávající JSON bez platného vlastníka zůstane zachován a jeho načtení selže; před spuštěním proveďte zálohovanou offline migraci s explicitními skutečnými vlastníky. REST a MCP nemají autentizaci; demo porty ponechte na loopbacku nebo důvěryhodné izolované síti. `/health` je kontrola dostupnosti procesu, nikoli připravenosti úložiště.

Pokud používáte pouze demonstrační data vytvořená před zavedením povinného vlastníka, zastavte všechny instance API a odstraňte nakonfigurovaný soubor `data/todos.json`. Relativní cesta se vyhodnocuje vůči pracovnímu adresáři aplikace. Při dalším přístupu k úložišti se ukázková data znovu vytvoří, pokud je jejich generování povoleno.

Při demonstraci v Dockeru lze sdílený datový svazek odstranit příkazem `docker compose down -v`. Kontejnery následně spusťte pomocí `docker compose up -d`.

Tento postup je určen pouze pro postradatelná demonstrační data. Skutečná data místo odstranění zálohujte a migrujte.

### Optimistic concurrency

Každý úkol obsahuje hodnotu `version`, která začíná na `1`. Úspěšné aktualizace ji zvyšují. Požadavek `PUT` musí obsahovat verzi, kterou klient při čtení získal:

```json
{
  "title": "Updated task",
  "userId": "3f2a8c1e-5b7d-4e9a-8c2f-1d6b9e0a7c45",
  "description": "Example update",
  "priority": "Normal",
  "isCompleted": false,
  "version": 1
}
```

Pokud mezitím úkol změnila jiná operace, požadavek se zastaralou verzí dostane **HTTP `409 Conflict`** a novější uložená data zůstanou zachována. Klient by měl aktuální úkol znovu načíst a před opakováním aktualizace konflikt vyřešit.

## Spuštění dvou instancí API

Nejdříve aplikaci sestav v režimu Release. Potom otevři **dva samostatné terminály PowerShellu** v kořenovém adresáři repozitáře. Oba musí odkazovat na stejný absolutní JSON soubor.

**Terminál A:**

```powershell
$env:TodoStorage__FilePath = Join-Path $env:TEMP "ZeroVP-MultiInstance\todos.json"
$env:TodoStorage__SeedSampleData = "false"
$env:DOTNET_ENVIRONMENT = "Production"
dotnet run --project src/UAI.ZeroVP.API --configuration Release --no-build --no-launch-profile -- --urls http://127.0.0.1:5258
```

**Terminál B:**

```powershell
$env:TodoStorage__FilePath = Join-Path $env:TEMP "ZeroVP-MultiInstance\todos.json"
$env:TodoStorage__SeedSampleData = "false"
$env:DOTNET_ENVIRONMENT = "Production"
dotnet run --project src/UAI.ZeroVP.API --configuration Release --no-build --no-launch-profile -- --urls http://127.0.0.1:5259
```

Ve třetím terminálu ověř odlišná ID instancí:

```powershell
Invoke-RestMethod http://127.0.0.1:5258/api/info
Invoke-RestMethod http://127.0.0.1:5259/api/info
```

Vytvoř úkol přes instanci A a ihned ho načti přes B:

```powershell
$task = Invoke-RestMethod -Uri http://127.0.0.1:5258/api/todos `
    -Method Post -ContentType "application/json" `
    -Body '{"title":"Shared storage test","userId":"3f2a8c1e-5b7d-4e9a-8c2f-1d6b9e0a7c45","priority":"Normal"}'
Invoke-RestMethod "http://127.0.0.1:5259/api/todos/$($task.id)"
```

Každou instanci ukonči `Ctrl+C`. Podrobnosti najdeš v [návodu pro více instancí](docs/multi-instance.md).

## Testování

Kompletní sadu .NET testů spusť z kořenového adresáře:

```powershell
dotnet test UAI.ZeroVP.sln --configuration Release
```

Autoritativním zdrojem aktuálního počtu a výsledků testů je výstup příkazu `dotnet test`. Relevantní testovací třídy:

- `JsonFileTodoRepositoryTests` — JSON persistence a inicializace.
- `JsonFileMultiInstanceTests` — dvě instance repozitáře nad jedním souborem, souběžné zápisy, konflikty verzí a integrita souboru.
- `TodoConcurrencyTests` — zvyšování verzí přes HTTP, zastaralé aktualizace a `409 Conflict`.
- `ApiLoadTests` a `HttpPerformanceTests` — HTTP zátěžové testování a měření doby odezvy.

Šest JSON multi-instance testů používá samostatné objekty repozitáře **v jednom procesu OS**. Pro ověření dvou skutečných procesů API a sdíleného úložiště spusť samostatný PowerShell integrační test:

```powershell
dotnet build UAI.ZeroVP.sln --configuration Release
powershell.exe -NoProfile -ExecutionPolicy Bypass -File ".\scripts\test-multi-instance.ps1"
```

Skript spustí dvě API, ověří různá ID instancí, viditelnost sdílených dat, odmítnutí zastaralého zápisu, 40 souběžných zápisů a validitu JSON a poté procesy ukončí. Používá dočasná testovací data. Poslední provedení skončilo hlášením `ALL MULTI-PROCESS TESTS PASSED`.

PowerShell test **není součástí** `dotnet test` ani se automaticky nespouští v CI. Je potřeba ho spustit zvlášť; `ExecutionPolicy Bypass` se v uvedeném příkazu vztahuje jen na nově spuštěný proces PowerShellu. Spouštěj pouze skript z důvěryhodného zdroje.

## Swagger a OpenAPI

API vystavuje OpenAPI dokument pomocí .NET 10 a při povolení také Swagger UI. Swagger je standardně zapnutý v `Development` a lze ho explicitně povolit pomocí:

```powershell
$env:Swagger__Enabled = "true"
```

Projekt také obsahuje ukázkové HTTP požadavky v [`src/UAI.ZeroVP.API/UAI.ZeroVP.API.http`](src/UAI.ZeroVP.API/UAI.ZeroVP.API.http).

## Docker

API lze spustit v kontejnerech. `docker-compose.yml` spustí **tři instance API**, které sdílejí jeden perzistentní JSON soubor přes pojmenovaný Docker volume:

```powershell
docker compose up --build -d
```

| Služba | URL |
| --- | --- |
| `api-1` | http://localhost:5001 |
| `api-2` | http://localhost:5002 |
| `api-3` | http://localhost:5003 |

Swagger UI je v kontejnerech zapnutý, například na http://localhost:5001/swagger. Instance zastavíš příkazem `docker compose down` (data ve volume zůstanou) nebo `docker compose down -v` (smaže i sdílená data). Postup ověření a podrobnosti popisuje [návod k Dockeru](docs/docker.md) (v angličtině).

Původní případové studie z výuky (`case-study-a-dockerfile`, `case-study-b-tooling`, `case-study-c-configuration`) jsou ve větvi `case-study`.

## Další dokumentace

- [Architektura projektu](docs/architecture.md)
- [Využití standardních abstrakcí .NET](docs/dotnet-abstractions.md) (v angličtině)
- [Audit kódu](docs/code-audit.md) (v angličtině)
- [Multi-instance JSON úložiště](docs/multi-instance.md)
- [Docker a Docker Compose](docs/docker.md)
- [Výkon API](docs/api-performance.md)
- [HTTP zátěžové testování](docs/api-load-testing.md)
- [Dokumentace OpenAPI](docs/OpenAPI.md)
- [Zabezpečení](docs/security.md)

Zdrojové soubory C# používají podle `.editorconfig` UTF-8 s BOM; Markdown soubory používají UTF-8 a konce řádků LF.

## MCP

Lokální spuštění, kontrakty nástrojů a omezení popisuje [dokumentace MCP](docs/mcp.md).

## Agentní workflow

Skill `/issue-to-pr` pro Claude Code implementuje GitHub issue, dokončí dokumentaci a OpenAPI před závěrečnou QA a před publikací přesného kandidáta vyžaduje nezávislé review a kontrolní bránu v Pythonu. Vyžaduje Python 3.10+, Git, GitHub CLI a .NET 10. Schválení a merge zůstávají na člověku. Podrobnosti popisuje [dokumentace skillu](.claude/skills/issue-to-pr/README.md).

Návrh workflow, jeho vyhodnocení na ukázkových issues včetně C# revieweru a srovnání s GitHub Copilotem popisuje [technická zpráva](docs/issue-to-pr.md) (v angličtině).

Skill `/review-pr` pro Claude Code zkontroluje pull request podle pravidel repozitáře a přidá k němu jeden komentář se zjištěními ke kvalitě kódu, vrstvám, testům a dokumentaci. Pouze komentuje, nikdy neschvaluje ani nemerguje. Podrobnosti popisuje [dokumentace revieweru](.claude/skills/review-pr/README.md) (v angličtině).

Všichni agenti projektu se řídí souborem [`SOUL.md`](SOUL.md), který definuje jejich identitu, pravidla kódu a architektury tohoto repozitáře a hranice toho, co smějí dělat (v angličtině).
