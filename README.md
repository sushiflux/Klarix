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

### Handbuch

Das Handbuch beschreibt jede Seite, die Installation, die Datensicherung und den Datenschutz. Es ist in Klarix selbst
über das Buch-Symbol oben rechts erreichbar und liegt als PDF bei: [Handbuch (Deutsch)](docs/handbuch/de/HANDBUCH.md),
[PDF](docs/handbuch/de/Klarix-Handbuch.pdf).

### Installation

Klarix braucht eine **PostgreSQL**-Datenbank (die Datenbank und ihr Benutzer müssen vor dem ersten Start
existieren). Beim allerersten Aufruf richtest du das erste Administratorkonto mit einem **Setup-Code** ein, den Klarix
bei jedem Start in sein Log (Docker, Unraid) und in die Datei `setup-code.txt` im Datenordner schreibt, solange noch
kein Konto existiert. Der Standardport ist **8080**.

| Ziel | Anleitung |
|---|---|
| Unraid | [deploy/unraid/HOW-TO-DEPLOY.md](deploy/unraid/HOW-TO-DEPLOY.md), Vorlage [deploy/unraid/klarix.xml](deploy/unraid/klarix.xml) |
| Windows Server (IIS) | [deploy/windows_server/HOW-TO-DEPLOY.md](deploy/windows_server/HOW-TO-DEPLOY.md), Installer auf der Release-Seite |
| Docker Compose (empfohlen) | Dateien `klarix-compose.yaml` und `klarix.env.example` auf der Release-Seite, Anleitung unten |
| Docker | Image `ghcr.io/sushiflux/klarix` (siehe unten) |

**Docker Compose** startet Klarix, die Datenbank und eine automatische Datenbank-Sicherung (alle 6 Stunden) zusammen:

1. Lade `klarix-compose.yaml` und `klarix.env.example` von der Release-Seite. Speichere sie in einem leeren Ordner als `compose.yaml` und `.env`.
2. Trage in `.env` hinter `POSTGRES_PASSWORD=` ein langes, zufälliges Passwort ein.
3. Starte mit `docker compose up -d` und öffne `http://127.0.0.1:8080`. Den Setup-Code zeigt `docker compose logs klarix`.

Optional gibt es den **Updater** für Updates per Klick in der App (Compose-Profil `updater`). Er bekommt Zugriff auf Docker und ist deshalb standardmäßig aus. Was das bedeutet, steht im Handbuch, Kapitel „Installation und Betrieb“, Abschnitt „Updates per Klick einrichten“.

**Docker**, minimal:

```bash
docker run -d --name klarix --restart unless-stopped \
  --security-opt no-new-privileges:true --cap-drop ALL --cap-add CHOWN --cap-add SETUID --cap-add SETGID \
  --read-only --tmpfs /tmp \
  -p 8080:80 -v klarix-data:/data \
  -e DB_HOST=<postgres-host> -e DB_PORT=5432 -e DB_NAME=klarix -e DB_USER=<user> -e DB_PASSWORD=<password> \
  -e PUID=99 -e PGID=100 \
  ghcr.io/sushiflux/klarix:latest
```

Der Container läuft nie als root (`PUID`/`PGID`, `0` wird abgelehnt). Das Volume `/data` enthält die beim
ersten Start erzeugten Schlüssel; sichere es zusammen mit der Datenbank. Rufst du Klarix über einen Namen auf oder
betreibst es hinter einem Reverse Proxy, setze `ALLOWED_HOSTS` (und `TRUSTED_PROXIES`); Einzelheiten stehen im Handbuch.
Hast du Fluxo schon laufen, behalte deinen bisherigen Datenordner und tausche nur das Image (Handbuch, Kapitel „Umstieg von Fluxo“).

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

### Manual

The manual describes every page, installation, backup and privacy. It opens inside Klarix from the book symbol at the top
right and comes as a PDF: [Handbook (English)](docs/handbuch/en/HANDBOOK.md), [PDF](docs/handbuch/en/Klarix-Handbook.pdf).

### Installation

Klarix needs a **PostgreSQL** database (the database and its user must exist before the first start). On the
very first visit you set up the first administrator account with a **setup code** that Klarix writes into its log (Docker,
Unraid) and into the file `setup-code.txt` in the data folder on every start as long as no account exists. The default port is **8080**.

- Unraid: [deploy/unraid/HOW-TO-DEPLOY.md](deploy/unraid/HOW-TO-DEPLOY.md) and the template
  [deploy/unraid/klarix.xml](deploy/unraid/klarix.xml)
- Windows Server (IIS): installer on the release page, see
  [deploy/windows_server/HOW-TO-DEPLOY.md](deploy/windows_server/HOW-TO-DEPLOY.md) (German)
- Docker Compose (recommended): files `klarix-compose.yaml` and `klarix.env.example` on the release page, steps below
- Docker: image `ghcr.io/sushiflux/klarix`, command below

**Docker Compose** starts Klarix, the database and an automatic database backup (every 6 hours) together:

1. Download `klarix-compose.yaml` and `klarix.env.example` from the release page. Save them in an empty folder as `compose.yaml` and `.env`.
2. In `.env` enter a long, random password after `POSTGRES_PASSWORD=`.
3. Start with `docker compose up -d` and open `http://127.0.0.1:8080`. `docker compose logs klarix` shows the setup code.

Optionally the **updater** installs updates by one click in the app (Compose profile `updater`). It gets access to Docker and is therefore off by default. What that means is in the manual, chapter "Installation and operation", section "Setting up updates by one click".

Plain Docker without Compose:

```bash
docker run -d --name klarix --restart unless-stopped   --security-opt no-new-privileges:true --cap-drop ALL --cap-add CHOWN --cap-add SETUID --cap-add SETGID   --read-only --tmpfs /tmp   -p 8080:80 -v klarix-data:/data   -e DB_HOST=<postgres-host> -e DB_PORT=5432 -e DB_NAME=klarix -e DB_USER=<user> -e DB_PASSWORD=<password>   -e PUID=99 -e PGID=100   ghcr.io/sushiflux/klarix:latest
```

The container never runs as root. Behind a reverse proxy, or when you open Klarix by a name, set `ALLOWED_HOSTS` (and
`TRUSTED_PROXIES`); the manual has the details. If you already run Fluxo, keep your existing data folder and only swap the image (manual, chapter "Moving from Fluxo"). Channels: `:latest` (releases), `:beta`, `:nightly`. The changelogs are
[CHANGELOG.md](CHANGELOG.md), [CHANGELOG.beta.md](CHANGELOG.beta.md) and
[CHANGELOG.nightly.md](CHANGELOG.nightly.md).

### License

Klarix is source-available: the code is public, but it is not open source in the sense of the Open Source Definition. It is licensed under the [PolyForm Shield License 1.0.0](LICENSE). In short (a plain summary, not legal advice; the license text decides):

- Free use, private and commercial.
- Changes for your own use are allowed.
- Excluded is offering a product that competes with Klarix.
- No warranty.
- The license may become more open later. Going from open to strict later is harder than the other way round, which is why the strict license comes first.

Required notices and an additional permission for the bundled library libfintx (LGPL-3.0) are in [NOTICE](NOTICE). The name "Klarix" and the logo are not covered by the code license. All other components and their licenses are listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

© 2026 SushiFlux
