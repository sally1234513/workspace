# ВендСеть — информационная система сети вендинговых аппаратов

Проект выполнен на **C# (.NET 8)** и **PostgreSQL**. Всё, что нужно для запуска, лежит в этой папке.

## Состав проекта

| Папка / файл | Что внутри |
|---|---|
| `database/` | SQL-скрипты: создание базы, схема (3НФ) с данными, проверка ограничений |
| `src/Vending.Api` | REST API (ASP.NET Core 8, EF Core, JWT, Swagger) |
| `src/Vending.Desktop` | Личный кабинет франчайзера — настольное приложение (Avalonia UI, MVVM, без WebView) |
| `src/Vending.Web` | Веб-модуль: ТА, календарь обслуживания, график работ (ASP.NET Core MVC, RU/EN, HTTPS) |
| `src/Vending.Mobile` | Мобильное приложение инженера (.NET MAUI, Android) |
| `src/Vending.Shared` | Общие контракты (DTO) для всех модулей |
| `tests/Vending.SeleniumTests` | Автотесты интерфейса веб-модуля (Selenium, xUnit) |
| `postman/` | Коллекция Postman и окружение |
| `docs/` | Тест-кейсы (XLSX), диаграммы (.drawio + .pdf), примеры экспорта |
| `presentation/` | Презентация (PPTX), план и текст выступления |
| `screenshots/` | Скриншоты работы: `desktop` (34), `web` (20), `api` (5) |
| `import/` | Примеры файлов для импорта ТА (.xlsx, .csv) |
| `mobile/ServiceEngineer.apk` | Собранный APK мобильного приложения |
| `tools/` | Вспомогательные программы: скриншоты, диаграммы, документы |

## 1. Что нужно установить

- **PostgreSQL 13 или новее** (проверено на 15) — сервер и клиент `psql` либо pgAdmin / DBeaver.
- **.NET 8 SDK** — <https://dotnet.microsoft.com/download/dotnet/8.0>.
- Для тестов: браузер Chrome и драйвер к нему (Selenium скачивает драйвер сам), Node.js — для запуска коллекции Postman.
- Для сборки мобильного приложения: Android SDK и рабочая нагрузка `maui-android` (нужна только для пересборки APK).

## 2. Шаг 1. База данных PostgreSQL

Скрипты выполняются **по порядку**: `00` → `01` → `02` (последний — проверка, ничего не меняет).

### Способ 1 — pgAdmin 4

1. Подключитесь к серверу PostgreSQL (обычно `localhost:5432`).
2. Создайте базу `vending_db`: правый клик по «Базы данных» → «Создать» → «База данных…», имя `vending_db`, кодировка `UTF8` → «Сохранить».
   Если база уже есть, этот шаг пропустите.
3. Откройте `vending_db`, правый клик → «Query Tool».
4. Меню «Файл» → «Открыть» → выберите `database/01_vending_schema_and_data.sql` → нажмите **F5**.
5. Во вкладке «Сообщения» появится итог: 12 торговых автоматов, 5 компаний, 8 пользователей, 12 товаров, 2 251 продажа.

### Способ 2 — командная строка (psql)

```bash
psql -U postgres -h localhost -p 5432 -d postgres   -f database/00_create_database.sql
psql -U postgres -h localhost -p 5432 -d vending_db -f database/01_vending_schema_and_data.sql
psql -U postgres -h localhost -p 5432 -d vending_db -f database/02_проверка_ограничений.sql
```

Пароль вводится по запросу (или задайте переменную `PGPASSWORD`).

### Способ 3 — DBeaver

Создайте базу `vending_db` (ПКМ по серверу → «Создать» → «База данных»), откройте SQL-редактор, загрузите файл и выполните скрипт целиком (Ctrl+Alt+X).

### Что важно знать

- Файл `01_vending_schema_and_data.sql` можно запускать **повторно**: он сначала удаляет свои таблицы и представления, затем создаёт их заново и загружает данные.
- Кодировка файла — UTF-8. Если в pgAdmin русские буквы отображаются неверно, проверьте кодировку базы (должна быть UTF8).
- Даты в тестовых данных заданы относительно текущей даты, поэтому демонстрация всегда выглядит актуальной.
- Скрипт `02_проверка_ограничений.sql` выполняет 20 проверок и в конце отменяет все изменения. Ожидаемый итог: **20 из 20 проверок пройдено**.

## 3. Шаг 2. Запуск API

Укажите пароль от PostgreSQL в `src/Vending.Api/appsettings.json`:

```json
"Default": "Host=localhost;Port=5432;Database=vending_db;Username=postgres;Password=ваш_пароль"
```

Либо задайте переменную окружения (она важнее файла):

```bash
set ConnectionStrings__Default=Host=localhost;Port=5432;Database=vending_db;Username=postgres;Password=ваш_пароль
```

Запуск:

```bash
dotnet run --project src/Vending.Api --urls http://localhost:5080
```

- Swagger UI: <http://localhost:5080/swagger>
- Проверка доступности API: <http://localhost:5080/api/health>
- Проверка API вместе с PostgreSQL: <http://localhost:5080/api/health/ready> (при проблеме с БД вернёт HTTP 503).

### Диагностика обрывов подключения

- **Desktop и Mobile:** запросы, HTTP-статусы, время ответа и транспортные ошибки выводятся в консоль и записываются в `VendingSystem/logs/api-client.log` внутри системной папки `LocalApplicationData` пользователя. При достижении 2 МБ предыдущий лог сохраняется как `api-client.log.1`. Для Desktop в Debug-сборке консоль видна при запуске через `dotnet run`; Release-сборка остаётся обычным оконным приложением.
- **API:** входящие запросы, HTTP-статусы, длительность обработки, отключение клиента и исключения выводятся в консоль процесса `dotnet run`. События соединения с PostgreSQL также выводятся в лог API.
- **Web:** исходящие вызовы API логируются в консоль веб-приложения; на API будут видны соответствующие входящие запросы.
- В логах клиентов намеренно нет паролей, токенов, заголовков и тел запросов. Query-параметры URL скрываются.
- Для диагностики откройте `api-client.log`, воспроизведите проблему и сопоставьте время и URL с логом API. Если клиент пишет `transport_error`/`timeout_or_canceled`, но запрос не появляется в логе API, соединение не дошло до приложения (проверьте адрес API, порт, сеть и firewall). Если запрос виден, сравните его статус/время и сообщения PostgreSQL; `401/403` обычно означает авторизацию, а `5xx` — ошибку на стороне API/БД.

## 4. Шаг 3. Настольное приложение (личный кабинет)

```bash
dotnet run --project src/Vending.Desktop
```

Приложение обращается к API по адресу `http://localhost:5080`. Другой адрес — через переменную `VENDING_API_URL`.

## 5. Шаг 4. Веб-модуль

```bash
dotnet dev-certs https --trust
dotnet run --project src/Vending.Web --urls "https://localhost:8443;http://localhost:5001"
```

Откройте <https://localhost:8443>. Адрес API задаётся в `src/Vending.Web/appsettings.json` (`ApiBaseUrl`).

## 6. Тестовые пользователи

Пароль для всех — **`Password123!`** (в базе хранится BCrypt-хеш).

| Логин | Роль |
|---|---|
| `admin@vendset.ru` | Администратор (франчайзер) |
| `operator@vendset.ru` | Оператор |
| `engineer1@vendset.ru` … `engineer4@vendset.ru` | Выездной инженер |
| `smirnov@tdvend.ru`, `kovaleva@coffeemaster.ru` | Управляющий франчайзи |

## 7. Мобильное приложение инженера

Готовый файл — `mobile/ServiceEngineer.apk`. Установка на устройство или эмулятор:

```bash
adb install mobile/ServiceEngineer.apk
```

По умолчанию приложение обращается к `http://10.0.2.2:5080` (это компьютер с точки зрения эмулятора Android). Для реального устройства укажите адрес API в профиле приложения.

Пересборка:

```bash
dotnet build src/Vending.Mobile -f net8.0-android34.0 -c Release
```

## 8. Проверка и тестирование

```bash
# Автотесты веб-модуля (нужен запущенный веб-модуль)
set VENDING_WEB_URL=https://localhost:8443
dotnet test tests/Vending.SeleniumTests

# Коллекция Postman (нужен запущенный API)
npx newman run postman/VendingSystem.postman_collection.json -e postman/VendingSystem.postman_environment.json
```

Перед первым запуском тестов база должна быть в начальном состоянии (выполните скрипт `01`): тест импорта проверяет отсутствие дублей.

## 9. Документы

- `docs/Тест-кейсы_ЛК_франчайзера.xlsx` — 10 тест-кейсов интерфейса настольного приложения с шагами и скриншотами.
- `docs/diagrams/` — диаграмма вариантов использования, IDEF0 (контекстная и декомпозиция), диаграмма деятельности «Монитор ТА», wireframe мобильного приложения, ER-диаграмма БД. Каждая — в `.drawio`, `.pdf` и `.png`.
- `presentation/Презентация_ВендСеть.pptx` — презентация продукта (22 слайда).
- `presentation/План_презентации_и_речь.md` — план, текст выступления на 5 минут, ответы на вопросы.

## 10. Пересборка артефактов (необязательно)

```bash
dotnet run --project tools/Vending.Tools                    # аватары и примеры файлов импорта
dotnet run --project tools/Vending.Diagrams                 # диаграммы (.drawio, .pdf, .png)
dotnet run --project tools/Vending.Screenshots              # скриншоты настольного приложения
dotnet run --project tools/Vending.WebShots                 # скриншоты веб-модуля
dotnet run --project tools/Vending.ApiShots                 # скриншоты API
dotnet run --project tools/Vending.Docs                     # тест-кейсы и презентация
```

## 11. Что не входит в текущую версию

- Нет подключения к реальным торговым автоматам: связь, загрузка и деньги формируются API-эмулятором.
- Нет push-сервера для мобильных устройств и прогнозирования спроса.
- Мобильное приложение собрано в APK, но не запускалось на устройстве в среде разработки.
- Презентация проверена на соответствие формату Open XML; в PowerPoint в среде разработки не открывалась.
