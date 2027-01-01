# ZenithBeep

<div align="center" width="100%">
<img src="https://i.imgur.com/ovLUlWm.png" alt="logo" width="128" height="128" align="center">
</div>


Discord-бот на **.NET 8** и **DisCatSharp**. Проект развивается и пока находится на ранней стадии.

ZenithBeep умеет создавать временные голосовые комнаты, выдавать роли через реакции, проводить верификацию участников и воспроизводить музыку через Lavalink. В проекте также есть веб-панель для настройки бота и серверной верификации.

## Возможности

- временные голосовые комнаты;
- роли через reaction-кнопки;
- система заявок на верификацию с модерацией;
- PostgreSQL и автоматическое применение EF Core migrations;
- веб-панель с авторизацией через Discord OAuth2;
- воспроизведение музыки через Lavalink;
- Docker Compose для запуска на сервере.

## Требования

Для запуска на сервере нужны:

- Git;
- Docker Engine;
- Docker Compose plugin, команда `docker compose`;
- Discord-бот с токеном из [Discord Developer Portal](https://discord.com/developers/applications).

В настройках приложения Discord включите **Server Members Intent**. При добавлении бота используйте scopes `bot` и `applications.commands`.

## Быстрый deploy через Docker

### 1. Клонировать проект

```bash
git clone https://github.com/SylvesterFox/ZenithBeep.git
cd ZenithBeep
```

### 2. Создать конфигурацию

```bash
cp .env.example .env
chmod 600 .env
nano .env
```

Минимально укажите токен и одинаковый пароль PostgreSQL в двух местах:

```dotenv
TOKEN=ваш_токен_discord_бота
POSTGRES_PASSWORD=сложный_пароль
DATABASE_CONNECTION_STRING="Host=postgres;Port=5432;Database=zenithbeep;Username=zenithbeep;Password=сложный_пароль"
```

Файл `.env` содержит секреты. Не добавляйте его в Git и не публикуйте содержимое.

`COMMAND_GUILD_ID=0` регистрирует slash-команды глобально. Для разработки можно указать ID сервера, тогда команды появятся быстрее.

### 3. Запустить бота

```bash
docker compose up -d --build
```

Проверить состояние контейнеров и логи:

```bash
docker compose ps
docker compose logs -f bot
```

При первом запуске контейнер PostgreSQL создаст базу, а бот автоматически применит миграции.

## Музыка через Lavalink

Музыка отключена по умолчанию. В `.env` включите её:

```dotenv
AUDIO_SERVICES=true
LAVALINK_HOST=lavalink
LAVALINK_PORT=2333
LAVALINK_PASSWORD=youshallnotpass
```

Запустите Compose с дополнительным профилем:

```bash
docker compose -f docker-compose.yml -f docker-compose.music.yml up -d --build
```

Если меняете `LAVALINK_PASSWORD`, измените тот же пароль в `lavalink/application.yml`.

## Веб-панель

По умолчанию веб-панель отключена. Для локального доступа включите её в `.env`:

```dotenv
WEB_ENABLED=true
WEB_PUBLIC_URL=http://localhost:8080
DISCORD_CLIENT_ID=идентификатор_приложения
DISCORD_CLIENT_SECRET=секрет_приложения
BOT_ADMIN_IDS=discord_id_администратора
```

Добавьте в Discord Developer Portal redirect URL:

```text
http://localhost:8080/signin-discord
```

После запуска панель будет доступна на `http://localhost:8080`.

### Публикация панели через HTTPS

Для доступа из интернета используйте reverse proxy с HTTPS. В `.env` укажите публичный адрес:

```dotenv
WEB_ENABLED=true
WEB_PUBLIC_URL=https://bot.example.com
WEB_TRUSTED_PROXY=IP_вашего_reverse_proxy
```

В Discord Developer Portal добавьте:

```text
https://bot.example.com/signin-discord
```

Не открывайте порт PostgreSQL в интернет. В стандартном `docker-compose.yml` наружу публикуется только веб-порт, и по умолчанию он привязан к `127.0.0.1`.

## Обновление проекта

```bash
git pull --ff-only
docker compose up -d --build
```

Если используется Lavalink, применяйте обе compose-конфигурации:

```bash
git pull --ff-only
docker compose -f docker-compose.yml -f docker-compose.music.yml up -d --build
```

## Резервная копия PostgreSQL

Создать дамп базы:

```bash
docker compose exec -T postgres sh -c 'pg_dump -U "$POSTGRES_USER" -d "$POSTGRES_DB"' > backup.sql
```

В PowerShell:

```powershell
docker compose exec -T postgres sh -c 'pg_dump -U "$POSTGRES_USER" -d "$POSTGRES_DB"' > backup.sql
```

Восстановить дамп:

```bash
docker compose exec -T postgres psql \
  -U zenithbeep \
  -d zenithbeep < backup.sql
```

Для сохранения данных не удаляйте volume `zenithbeep_postgres`.

## Полезные команды

```bash
# Логи бота
docker compose logs -f bot

# Логи базы
docker compose logs -f postgres

# Перезапуск
docker compose restart bot

# Остановка без удаления данных
docker compose down
```

## Запуск без Docker

Для локальной разработки нужен .NET 8 SDK и PostgreSQL. Создайте `.env`, укажите `DATABASE_CONNECTION_STRING` с `Host=localhost`, затем выполните:

```bash
dotnet run --project ZenithBeep.DisCatSharp
```

## Проверка проекта

```bash
dotnet build ZenithBeep.DisCatSharp
dotnet run --project tests/ZenithBeep.Questions.Tests
python -m unittest discover -s scripts -v
```

## Лицензия и статус
- изменить цвет во вкладке **Общие**, убедиться через `/vclock` и `/beep`, что ответы видны только автору команды, и проверить сохранение цвета после перезапуска
- проверить отправку ответа в канале без Attach Files и неизменность цвета на другом сервере
- опубликовать панель, добавить вопросы всех трёх типов, изменить порядок и заполнить анкету под обычным участником через существующую кнопку;
- после отправки проверить в `docker compose logs --since 5m bot` строки `Verification modal … acknowledged` и `Verification application … posted to channel …`. Первая подтверждает ответ Discord на отправку формы, вторая — публикацию заявки и сохранение ID сообщения;
- проверить невозможность повторной подачи и решения без прав модератора;
- сверить ответы в веб-панели и Discord, принять заявку в веб-панели и проверить выдачу роли, блокировку кнопок в Discord и запись в истории;
- попробовать одновременно принять и отклонить другую заявку через Discord и веб-панель, убедиться, что сохранено только одно решение;
- отказать другой заявке и проверить ЛС и `/verification-status`;
- перезапустить бота с активной заявкой, проверить кнопки старого сообщения;
- войти двумя Discord-аккаунтами с разными правами и убедиться в изоляции настроек серверов и админ-панели;
- изменить статус бота и перезапустить его, убедиться, что настройки восстановились;
- проверить существующие команды голосовых комнат, ролей и музыки.


Проект развивается. API и настройки могут измениться в следующих версиях.
