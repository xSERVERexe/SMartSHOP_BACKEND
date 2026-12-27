# SMartSHOP API

Backend aplikacji e-commerce **SMartSHOP** zbudowany w **ASP.NET Core Web API** z **PostgreSQL** i **Entity Framework Core**. Projekt koncentruje się na bezpieczeństwie (JWT, role), inteligentnym wyszukiwaniu (Ollama), zarządzaniu stanem magazynowym oraz ochronie przed wyścigami danych (**race condition**).

## Najważniejsze funkcje

- **Produkty i kategorie** – pełny CRUD z paginacją, filtrowaniem po kategoriach oraz walidacją danych.
- **Inteligentne wyszukiwanie (AI search + SQL fallback)** – integracja z **Ollamą (`qwen2.5:3b`)** do poprawiania literówek i analizy zapytań oraz bezpiecznym przejściem na wyszukiwanie SQL w razie timeoutu lub niedostępności modelu.
- **Autoryzacja i role (`JWT`)** – rejestracja, logowanie oraz uprawnienia `User` / `Admin`.
- **Zamówienia i stan magazynowy** – atomowe sprawdzanie i zmniejszanie stanu magazynowego w bazie danych przy składaniu zamówienia.
- **Obsługa konfliktów współbieżności** – zwracanie statusu `409 Conflict` z komunikatem JSON, gdy w trakcie składania zamówienia zabraknie towaru.
- **Migracje i seedowanie danych** – Entity Framework Core z PostgreSQL.

## Stack technologiczny

- ASP.NET Core Web API
- Entity Framework Core
- PostgreSQL
- Ollama (`qwen2.5:3b`)
- JWT Bearer Authentication
- Swagger / OpenAPI

## Ochrona przed race condition

Aby zapobiec sytuacji, w której dwóch użytkowników jednocześnie kupi ostatnią sztukę produktu:

1. Endpoint `POST /api/orders` wykonuje atomową weryfikację i aktualizację `StockQuantity`.
2. Przy niewystarczającym stanie magazynowym API zwraca **`409 Conflict`** (stan nigdy nie spada poniżej zera).
3. Mechanizm został zweryfikowany testem równoległych żądań w PowerShellu - zamówienia mieszczące się w limicie kończą się `201 Created`, a nadmiarowe dostają `409 Conflict`.

## Uruchomienie lokalne

### Wymagania

- .NET SDK
- PostgreSQL
- Ollama _(opcjonalnie – bez niej działa fallback SQL)_

### Kroki

1. Przejdź do katalogu API:
   ```bash
   cd SMartSHOP.Api
   ```
2. Ustaw connection string do PostgreSQL oraz opcjonalną konfigurację Ollamy w `appsettings.Development.json`:
   ```json
   "Ollama": {
     "BaseUrl": "http://localhost:11434",
     "Model": "qwen2.5:3b",
     "TimeoutSeconds": 15,
     "KeepAlive": "30m"
   }
   ```
3. _(Opcjonalnie)_ Pobierz model dla wyszukiwarki AI:
   ```bash
   ollama pull qwen2.5:3b
   ```
4. Nałóż migracje i uruchom projekt:
   ```bash
   dotnet ef database update
   dotnet run
   ```
5. Dokumentacja Swagger będzie dostępna pod adresem wyświetlonym w konsoli (np. `https://localhost:<port>/swagger`).

## Reset bazy do danych startowych

```bash
dotnet ef database drop --force
dotnet ef database update
dotnet run
```

## Powiązane repozytorium

- Frontend (Angular): `SMartSHOP_FRONTEND`
