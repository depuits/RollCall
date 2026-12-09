# RollCall

A table reservation platform for game nights. Members of a Discord server log in with Discord, reserve tables for a game they want to play, and other members join the open seats.

## Features

**Members**
- Log in with Discord (restricted to members of one Discord server, optionally one role)
- Browse upcoming game nights with the number of free tables
- Create a reservation: name, game, description, number of tables and max players
- Join and leave reservations with open seats
- "My reservations" overview

**Hosts** (the member who created a reservation)
- Add registered members or guests (people without an account) by name
- Remove players, edit or cancel the reservation

**Admins**
- Create, edit, publish and delete game nights
- Manage hosts' reservations on behalf of anyone
- Promote and demote other admins

## Rules

- A game night has a fixed number of tables. Open reservations take tables, and cancelling frees them.
- Reservations can only be made, joined or changed while the booking window (opens/closes) is open. Admins are exempt.
- A member can take part in **one open reservation per game night**, as host or as player.
- The host takes the first seat and can't leave, only cancel.
- Unpublished game nights are only visible to admins.

## Tech stack

- .NET 10, Blazor Server (interactive)
- SQLite with EF Core (migrations applied automatically on startup)
- Discord login via `AspNet.Security.OAuth.Discord` (OAuth2 + cookie session)
- Bootstrap and Bootstrap Icons for the UI
- Docker image, built by GitHub Actions and published to the GitHub Container Registry (GHCR)

## Getting started (Docker)

The app ships as a Docker image, published to the GitHub Container Registry on every push to `main`:

```
ghcr.io/depuits/rollcall
```

### What you need

- A server with Docker and Docker Compose
- A reverse proxy that terminates HTTPS for your domain (an nginx example is below)
- A Discord server you manage, whose members should get access

### 1. Create the Discord application

1. Go to https://discord.com/developers/applications, create a **New Application** and open **OAuth2**.
2. Copy the **Client ID** and **Client Secret**.
3. Under **Redirects**, add `https://<your-domain>/signin-discord` and click **Save Changes**. It must match exactly, including `https`.
4. In Discord, enable **Developer Mode** (User Settings > Advanced). Right-click your server and copy the **Server ID**. Optionally copy a **Role ID** (Server Settings > Roles) if only members with a certain role should get in.

### 2. Create the compose file

On the server:

```bash
mkdir -p ~/rollcall && cd ~/rollcall
curl -o docker-compose.yml https://raw.githubusercontent.com/depuits/rollcall/main/docker-compose.example.yml
chmod 600 docker-compose.yml
```

Edit `docker-compose.yml`: replace every `CHANGE_ME` value in the `environment` section with the values from step 1. See [`docker-compose.example.yml`](docker-compose.example.yml) for the full file.

Start it:

```bash
docker compose up -d
docker compose logs -f
```

### 3. Set up the reverse proxy

The container listens on port 8080 and is bound to `127.0.0.1` in the example, so only a proxy on the same host can reach it. That matters because the app trusts the `X-Forwarded-*` headers. The proxy must pass them on, and it must support WebSockets, because Blazor Server's interactivity runs over one. Without the WebSocket headers the page loads but nothing responds to clicks.

nginx example:

```nginx
map $http_upgrade $connection_upgrade {
    default upgrade;
    ''      close;
}

server {
    listen 80;
    server_name rollcall.example.com;

    location / {
        proxy_pass http://127.0.0.1:8080;
        proxy_http_version 1.1;

        proxy_set_header Host $host;
        proxy_set_header X-Real-IP $remote_addr;
        proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
        proxy_set_header X-Forwarded-Proto $scheme;

        proxy_set_header Upgrade $http_upgrade;
        proxy_set_header Connection $connection_upgrade;
        proxy_read_timeout 3600s;
    }
}
```

Add TLS with certbot (`sudo certbot --nginx -d rollcall.example.com`). If you already have a `map $http_upgrade` in your nginx config, don't define it twice.

### 4. Log in as the first admin

**Log in yourself first.** The first user to ever log in becomes admin, and a new database starts empty. Don't share the URL before you have logged in. After that, admins manage other admins on the **Manage users** page.

### Configuration

All settings are environment variables in the `environment` section of the compose file. The double underscore stands for the `:` in the setting name.

| Variable | Required | Description |
|---|---|---|
| `Discord__ClientId` | yes | OAuth2 client ID |
| `Discord__ClientSecret` | yes | OAuth2 client secret |
| `Discord__GuildId` | yes | Only members of this Discord server can log in |
| `Discord__RequiredRoleId` | no | If set, members also need this role |
| `TZ` | recommended | Time zone, e.g. `Europe/Brussels`. "Today" and the booking window use the server's local time, and containers default to UTC |

Quote the values in the compose file. Discord IDs are long numbers, and quoting keeps YAML from treating them as numbers. A `$` in a value must be written as `$$`.

These are already set in the image and normally need no change: `ConnectionStrings__Default` (`Data Source=/data/rollcall.db`), `DataProtection__KeysPath` (`/data/keys`), `ASPNETCORE_HTTP_PORTS` (`8080`) and `ASPNETCORE_FORWARDEDHEADERS_ENABLED` (`true`).

### Image tags

| Tag | Published when | Use |
|---|---|---|
| `latest` | every push to `main` | newest build |
| `sha-<commit>` | every push to `main` | pin an exact build, roll back to a known one |
| `1.2.3`, `1.2` | pushing a git tag like `v1.2.3` | versioned releases |

Pull requests only test that the image builds and are not published. For production, pin a `sha-` or version tag in the compose file instead of `latest`, so updates are a deliberate change. Rolling back means putting the previous tag back.

### Volumes

| Volume | Container path | Contains |
|---|---|---|
| `rollcall-data` | `/data` | the SQLite database (`rollcall.db`, plus `-wal` and `-shm` files while running) and the data protection keys (`keys/`) |

- **Losing the database** loses all game nights and reservations.
- **Losing the keys** logs everyone out, because the login cookies can no longer be decrypted.
- Back up the volume regularly. A simple snapshot, ideally while the container is stopped:

  ```bash
  docker compose stop
  docker run --rm -v rollcall-data:/data -v "$(pwd)":/backup alpine \
    tar czf /backup/rollcall-data-$(date +%F).tgz -C /data .
  docker compose start
  ```

  (Compose may prefix the volume name with the project folder name, check with `docker volume ls`.)

### Updating

After the GitHub Actions run for your push is green (and after changing the tag in the compose file, if you pin one):

```bash
docker compose pull && docker compose up -d
```

Database migrations are applied automatically on startup.

## Authentication and admins

- Login is restricted to members of the configured Discord server (and role, if set). Everyone else lands on `/access-denied`.
- The membership check happens at login only. Sessions expire after 7 days, after which the check runs again.
- The first user ever to log in becomes admin. Admins manage other admins on the **Manage users** page. An admin can't remove their own admin rights, and the last admin can't be demoted.
- Role changes take effect on the person's next request, because the login cookie is checked against the database.
- If you ever need to change a role directly in the database (the file is in the data volume), use the `sqlite3` tool on `rollcall.db`:

  ```bash
  sqlite3 rollcall.db "update Users set IsAdmin = 1 where DisplayName = 'SomeName';"
  ```

## Development

### Prerequisites

- .NET 10 SDK **and the ASP.NET Core 10 runtime**
  - Manjaro/Arch: `sudo pacman -S dotnet-sdk aspnet-runtime`
  - Check with `dotnet --list-runtimes`: you need `Microsoft.AspNetCore.App 10.x`
- EF Core CLI: `dotnet tool install --global dotnet-ef`
  - Add `~/.dotnet/tools` to your `PATH` if `dotnet ef` is not found
- A Discord application, created as in step 1 above

### Discord redirect for local development

Add a second redirect to the Discord application: `http://localhost:<port>/signin-discord`. The port is in `Properties/launchSettings.json`, for the profile you run. It must match exactly, including `http` or `https`.

### Configuration (user secrets)

Secrets are never stored in the repository. From the project folder:

```bash
dotnet user-secrets init
dotnet user-secrets set "Discord:ClientId" "<client id>"
dotnet user-secrets set "Discord:ClientSecret" "<client secret>"
dotnet user-secrets set "Discord:GuildId" "<server id>"
dotnet user-secrets set "Discord:RequiredRoleId" "<role id>"   # optional
```

| Key | Required | Description |
|---|---|---|
| `Discord:ClientId` | yes | OAuth2 client ID |
| `Discord:ClientSecret` | yes | OAuth2 client secret |
| `Discord:GuildId` | yes | Only members of this server can log in |
| `Discord:RequiredRoleId` | no | If set, members also need this role |
| `ConnectionStrings:Default` | no | SQLite connection string. Defaults to `Data Source=rollcall.db` from `appsettings.json` |

User secrets are only loaded in the `Development` environment.

### Run

```bash
dotnet watch run --launch-profile http
```

The database (`rollcall.db`) is created and migrated automatically on startup. `dotnet watch` applies most code and Razor changes live. Changes to `Program.cs` or the data model need a restart.

In VS Code, `.vscode/tasks.json` has a `watch` task that does the same (Ctrl+Shift+B). Note that the open-source build of VS Code can't use Microsoft's C# debugger. See the C# extension's license if you need breakpoints.

### Database migrations

Migrations are applied at startup, but you create them yourself when the model changes:

```bash
dotnet ef migrations add <Name>
```

Then restart the app. No `dotnet ef database update` is needed.

**Editing the database by hand:** EF Core stores GUIDs in SQLite as **uppercase text**, and SQLite compares text case-sensitively. A row inserted with a lowercase GUID can be read but not found by id. Always use uppercase GUIDs in manual inserts.

### Building the image locally

```bash
docker build -t rollcall:local .
docker run --rm -p 8080:8080 --env-file docker.env -e TZ=Europe/Brussels \
  -v rollcall-data:/data rollcall:local
```

`docker.env` holds the `Discord__...` variables, one `KEY=value` per line without quotes, and is git-ignored. Add `http://localhost:8080/signin-discord` as a redirect in the Discord portal to test locally.

### Project structure

```
Auth/                         Discord login, membership check, user creation, cookie validation
Data/                         EF Core models and AppDbContext
Forms/                        Form models used by the pages (validation, input conversion)
Services/                     Business rules and database access (game nights, reservations, users)
Migrations/                   EF Core migrations
Components/                   Blazor pages, layout and shared components
Dockerfile                    Container image
docker-compose.example.yml    Example compose file for deployment (placeholders only)
.github/workflows/            Builds and publishes the image to GHCR
```

Pages stay thin: every rule (capacity, ownership, booking window, one reservation per night) is enforced in the services, and the UI only mirrors it.

## Roadmap

- [ ] Notifications or Discord bot integration (reminders, "you were added to a table")
- [ ] Waiting lists
- [ ] Concurrency protection beyond the current checks (two people taking the last table at the same instant)
- [ ] History view for past and cancelled reservations
- [ ] Nicer styling and mobile layout
- [ ] Automated backups of the SQLite file
- [ ] Tests (using `FakeTimeProvider` for the booking window rules)
- [ ] Possibly migrate from `AspNet.Security.OAuth.Discord` to the OpenIddict client (recommended by the package maintainers for new apps)

## License

TBD