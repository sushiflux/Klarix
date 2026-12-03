<p align="center">
  <img src="branding/logo.png" alt="Klarix" width="96">
</p>

# Klarix

**[Deutsch](#deutsch) · [English](#english)**

---

<a id="deutsch"></a>
## Deutsch

**Deine Finanzen – klar im Blick.** Vormals Fluxo: Bestehende Installationen laufen nach dem Update weiter, Daten, Konten und Anmeldungen bleiben. Was du beim Umstieg beachtest, steht im Handbuch im Kapitel „Umstieg von Fluxo“.

Klarix ist eine Haushaltsbuch-App, die du selbst betreibst. Sie verbindet sich über FinTS direkt mit deiner
deutschen Bank, deine Umsätze kommen also ohne Drittanbieter an. Du sortierst sie in Kategorien, planst
Budgets, Sparziele und Schulden und behältst alles auf einem Dashboard im Blick.

### Funktionen

- Bankanbindung über FinTS/HBCI (häufige deutsche Banken vorausgewählt, jede andere Bank mit eigener FinTS-URL), auch mit App-Bestätigung
  (Push-TAN)
- Transaktionen mit Kategorien, wiederkehrenden Zahlungen und Auffälligkeiten
- Budgets, Sparziele und Schuldenverwaltung
- Dashboard mit Kennzahlen und Auswertungen
- Mehrere Benutzer mit Rollen, Zwei-Faktor-Anmeldung (TOTP) sowie Sicherheitsschlüssel und Passkeys
- Alle Daten in einer einzigen Datei, mit automatischen, geprüften Sicherungen

### Handbuch

Das Handbuch beschreibt jede Seite, die Installation, die Datensicherung und den Datenschutz. Es ist in Klarix selbst
über das Buch-Symbol oben rechts erreichbar und liegt als PDF bei: [Handbuch (Deutsch)](docs/handbuch/de/HANDBUCH.md),
[PDF](docs/handbuch/de/Klarix-Handbuch.pdf).

### Installation

Klarix läuft als **Programm unter Windows 11** (eigenes Fenster, kein Browser und kein Server nötig), mit **Docker** oder auf **Unraid**. Das Windows-Programm ist noch nicht digital signiert, Windows warnt deshalb beim Installieren. Klarix braucht **keine Datenbank-Software**. Alle Daten liegen in einer SQLite-Datei (`klarix.db`) im Datenordner, die Klarix
beim ersten Start selbst anlegt. Der Datenordner muss auf einem lokalen Laufwerk liegen (bei Unraid ein Cache- oder Pool-Pfad, nicht
`/mnt/user`). Beim allerersten Aufruf richtest du das erste Administratorkonto ein. Bei Docker und Unraid brauchst du dafür einen **Setup-Code**, den Klarix
bei jedem Start in sein Log und in die Datei `setup-code.txt` im Datenordner schreibt, solange noch
kein Konto existiert. Im Windows-Programm brauchst du keinen Code. Der Standardport bei Docker und Unraid ist **8080**.

| Ziel | Anleitung |
|---|---|
| Unraid | [deploy/unraid/HOW-TO-DEPLOY.md](deploy/unraid/HOW-TO-DEPLOY.md), Vorlage [deploy/unraid/klarix.xml](deploy/unraid/klarix.xml) |
| Windows 11 (Programm) | `Klarix-Setup-<Version>.exe` auf der Release-Seite, Anleitung im Handbuch (Abschnitt „Das Windows-Programm“) |
| Docker Compose (empfohlen) | Dateien `klarix-compose.yaml` und `klarix.env.example` auf der Release-Seite, Anleitung unten |
| Docker | Image `ghcr.io/sushiflux/klarix` (siehe unten) |

**Docker Compose** startet Klarix. Die App sichert ihre Datenbank selbst (nach jedem Start, alle 6 Stunden und vor jeder Datenbank-Aktualisierung, jede Sicherung wird geprüft):

1. Lade `klarix-compose.yaml` und `klarix.env.example` von der Release-Seite. Speichere sie in einem leeren Ordner als `compose.yaml` und `.env`. Für einen ersten Versuch musst du in `.env` nichts ändern.
2. Starte mit `docker compose up -d` und öffne `http://127.0.0.1:8080`. Den Setup-Code zeigt `docker compose logs klarix`.

Die Datei besteht im Kern aus diesem Dienst (gekürzter Ausschnitt, die vollständige Datei mit Updater liegt auf der Release-Seite):

```yaml
name: klarix

services:
  klarix:
    image: ghcr.io/sushiflux/klarix:${KLARIX_TAG:-latest}
    restart: unless-stopped
    environment:
      PUID: ${PUID:-1000}
      PGID: ${PGID:-1000}
    ports:
      - "${KLARIX_BIND:-127.0.0.1}:${KLARIX_PORT:-8080}:80"
    volumes:
      - data:/data
    security_opt:
      - no-new-privileges:true
    cap_drop:
      - ALL
    cap_add:
      - CHOWN
      - SETUID
      - SETGID
    read_only: true
    tmpfs:
      - /tmp

volumes:
  data:
```

Führe auf dieser Installation nie `docker compose down -v` aus: Die Option `-v` löscht die Volumes und damit deine Datenbank.

Optional gibt es den **Updater** für Updates per Klick in der App (Compose-Profil `updater`). Er bekommt Zugriff auf Docker und ist deshalb standardmäßig aus. Was das bedeutet, steht im Handbuch, Kapitel „Installation und Betrieb“, Abschnitt „Updates per Klick einrichten“.

**Docker**, minimal:

```bash
docker run -d --name klarix --restart unless-stopped \
  --security-opt no-new-privileges:true --cap-drop ALL --cap-add CHOWN --cap-add SETUID --cap-add SETGID \
  --read-only --tmpfs /tmp \
  -p 8080:80 -v klarix-data:/data \
  -e PUID=99 -e PGID=100 \
  ghcr.io/sushiflux/klarix:latest
```

Der Container läuft nie als root (`PUID`/`PGID`, `0` wird abgelehnt). Das Volume `/data` enthält die Datenbankdatei `klarix.db`, die beim
ersten Start erzeugten Schlüssel und die automatischen Sicherungen (Ordner `backups`); kopiere die Sicherungen und die Schlüssel regelmäßig an einen anderen Ort. Rufst du Klarix über einen Namen auf oder
betreibst es hinter einem Reverse Proxy, setze `ALLOWED_HOSTS` (und `TRUSTED_PROXIES`); Einzelheiten stehen im Handbuch.
Hast du Fluxo schon laufen, behalte deinen bisherigen Datenordner und tausche nur das Image (Handbuch, Kapitel „Umstieg von Fluxo“).

### Von PostgreSQL umsteigen

Frühere Versionen von Klarix brauchten eine PostgreSQL-Datenbank. Kommst du von einer solchen Version, kopiert Klarix deine Daten beim
ersten Start der neuen Version einmal selbst in die Datei `klarix.db`, prüft jede Tabelle und lässt die PostgreSQL-Datenbank unverändert.
Lass dafür deine bisherigen Datenbank-Angaben (`DB_HOST` und die übrigen `DB_*`) stehen und aktualisiere zuerst mit deiner bisherigen
Compose-Datei oder Unraid-Vorlage. Die Schritte, auch für den Probelauf und für Fehlermeldungen, stehen im Handbuch, Kapitel
„Installation und Betrieb“, Abschnitt „Umzug von PostgreSQL“.

### Kanäle und Versionen

| Kanal | Docker-Tag | Inhalt |
|---|---|---|
| Release | `:latest` | nur vollständige Releases (Standard) |
| Beta (β) | `:beta` | Betas und Releases |
| Nightly (α) | `:nightly` | Nightlies und Releases |

Zu jeder Version gibt es einen genauen Tag, z. B. `2026.11.12.13.557`. Was neu ist, steht in
[CHANGELOG.md](CHANGELOG.md) (Release), [CHANGELOG.beta.md](CHANGELOG.beta.md) und
[CHANGELOG.nightly.md](CHANGELOG.nightly.md).

### Lizenz

Klarix ist source-available: Der Quelltext ist öffentlich, aber es ist kein „Open Source“ im Sinne der Open-Source-Definition. Der Code steht unter der [PolyForm Shield License 1.0.0](LICENSE). Kurz gefasst (eine einfache Zusammenfassung, keine Rechtsberatung; maßgeblich ist der Lizenztext):

- Kostenlose Nutzung, privat und geschäftlich.
- Änderungen für den eigenen Gebrauch sind erlaubt.
- Ausgenommen ist das Anbieten eines Produkts, das mit Klarix im Wettbewerb steht.
- Ohne Gewährleistung.
- Die Lizenz kann später offener werden. Von offen zu streng zu wechseln ist später schwerer als umgekehrt, deshalb steht die strengere Lizenz am Anfang.

Pflichthinweise und eine Zusatzerlaubnis für die mitgelieferte Bibliothek libfintx (LGPL-3.0) stehen in [NOTICE](NOTICE). Der Name „Klarix“ und das Logo gehören nicht zur Code-Lizenz. Die übrigen verwendeten Komponenten und ihre Lizenzen stehen in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

© 2026 SushiFlux

---

<a id="english"></a>
## English

**Your finances – clear at a glance.** Formerly Fluxo: existing installations keep running after the update, and your data, accounts and sign-ins stay as they are. The manual chapter "Moving from Fluxo" explains what to look out for.

Klarix is a household budget app you run yourself. It connects directly to your German bank via FinTS, so your
transactions arrive without a third-party service. Sort them into categories, plan budgets, savings goals and
debts, and follow everything on a dashboard.

### Features

- Bank connection via FinTS/HBCI (common German banks preselected, any other bank with its own FinTS URL), including app confirmation (push TAN)
- Transactions with categories, recurring payments and anomalies
- Budgets, savings goals and debt tracking
- Dashboard with key figures and analyses
- Several users with roles, two-factor sign-in (TOTP), security keys and passkeys
- All data in a single file, with automatic, verified backups

### Manual

The manual describes every page, installation, backup and privacy. It opens inside Klarix from the book symbol at the top
right and comes as a PDF: [Handbook (English)](docs/handbuch/en/HANDBOOK.md), [PDF](docs/handbuch/en/Klarix-Handbook.pdf).

### Installation

Klarix runs as a **program on Windows 11** (its own window, no browser and no server needed), with **Docker** or on **Unraid**. The Windows program is not digitally signed yet, so Windows warns you when you install it. Klarix needs **no database software**. All data is kept in an SQLite file (`klarix.db`) in the data folder, which Klarix creates itself
on the first start. The data folder must be on a local drive (on Unraid a cache or pool path, not `/mnt/user`). On the
very first visit you set up the first administrator account. With Docker and Unraid you need a **setup code** that Klarix writes into its log and into the file `setup-code.txt` in the data folder on every start as long as no account exists. In the Windows program you need no code. The default port with Docker and Unraid is **8080**.

- Unraid: [deploy/unraid/HOW-TO-DEPLOY.md](deploy/unraid/HOW-TO-DEPLOY.md) and the template
  [deploy/unraid/klarix.xml](deploy/unraid/klarix.xml)
- Windows 11 (program): `Klarix-Setup-<version>.exe` on the release page, steps in the manual (section "The Windows program")
- Docker Compose (recommended): files `klarix-compose.yaml` and `klarix.env.example` on the release page, steps below
- Docker: image `ghcr.io/sushiflux/klarix`, command below

**Docker Compose** starts Klarix. The app backs up its database itself (after every start, every 6 hours and before every database update, and it verifies every backup):

1. Download `klarix-compose.yaml` and `klarix.env.example` from the release page. Save them in an empty folder as `compose.yaml` and `.env`. For a first try you do not need to change anything in `.env`.
2. Start with `docker compose up -d` and open `http://127.0.0.1:8080`. `docker compose logs klarix` shows the setup code.

At its core the file consists of this service (shortened excerpt; the full file with the updater is on the release page):

```yaml
name: klarix

services:
  klarix:
    image: ghcr.io/sushiflux/klarix:${KLARIX_TAG:-latest}
    restart: unless-stopped
    environment:
      PUID: ${PUID:-1000}
      PGID: ${PGID:-1000}
    ports:
      - "${KLARIX_BIND:-127.0.0.1}:${KLARIX_PORT:-8080}:80"
    volumes:
      - data:/data
    security_opt:
      - no-new-privileges:true
    cap_drop:
      - ALL
    cap_add:
      - CHOWN
      - SETUID
      - SETGID
    read_only: true
    tmpfs:
      - /tmp

volumes:
  data:
```

Never run `docker compose down -v` on this installation: the option `-v` deletes the volumes, and your database with them.

Optionally the **updater** installs updates by one click in the app (Compose profile `updater`). It gets access to Docker and is therefore off by default. What that means is in the manual, chapter "Installation and operation", section "Setting up updates by one click".

Plain Docker without Compose:

```bash
docker run -d --name klarix --restart unless-stopped   --security-opt no-new-privileges:true --cap-drop ALL --cap-add CHOWN --cap-add SETUID --cap-add SETGID   --read-only --tmpfs /tmp   -p 8080:80 -v klarix-data:/data   -e PUID=99 -e PGID=100   ghcr.io/sushiflux/klarix:latest
```

The container never runs as root. The volume `/data` holds the database file `klarix.db`, the keys and the automatic backups (folder `backups`); copy the backups and the keys to another place regularly. Behind a reverse proxy, or when you open Klarix by a name, set `ALLOWED_HOSTS` (and
`TRUSTED_PROXIES`); the manual has the details. If you already run Fluxo, keep your existing data folder and only swap the image (manual, chapter "Moving from Fluxo"). Channels: `:latest` (releases), `:beta`, `:nightly`. The changelogs are
[CHANGELOG.md](CHANGELOG.md), [CHANGELOG.beta.md](CHANGELOG.beta.md) and
[CHANGELOG.nightly.md](CHANGELOG.nightly.md).

### Moving from PostgreSQL

Earlier versions of Klarix needed a PostgreSQL database. If you come from such a version, Klarix copies your data once, itself, into the file
`klarix.db` on the first start of the new version, checks every table and leaves the PostgreSQL database unchanged. Keep your previous
database settings (`DB_HOST` and the other `DB_*`) in place for that, and update first with your current Compose file or Unraid template. The steps, including
the dry run and error messages, are in the manual, chapter "Installation and operation", section "Moving from PostgreSQL".

### License

Klarix is source-available: the code is public, but it is not open source in the sense of the Open Source Definition. It is licensed under the [PolyForm Shield License 1.0.0](LICENSE). In short (a plain summary, not legal advice; the license text decides):

- Free use, private and commercial.
- Changes for your own use are allowed.
- Excluded is offering a product that competes with Klarix.
- No warranty.
- The license may become more open later. Going from open to strict later is harder than the other way round, which is why the strict license comes first.

Required notices and an additional permission for the bundled library libfintx (LGPL-3.0) are in [NOTICE](NOTICE). The name "Klarix" and the logo are not covered by the code license. All other components and their licenses are listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

© 2026 SushiFlux
