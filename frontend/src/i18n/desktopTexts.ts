import i18n from './index'

// The Windows program is one installation on one PC: its users never think of a "server". These texts replace the wording of the
// shared catalogues (same keys as in locales/<lang>/<ns>.json, nested) while the program runs. The browser/server edition never
// applies them. Status pages are English in every language, so their texts are the same in both tables.
type Overrides = Record<string, Record<string, unknown>>

const STATUS: Overrides = {
  status: {
    '500': { title: 'Klarix error', text: 'Something went wrong inside Klarix. The error was logged. Please try again in a moment.' },
    offline: { title: 'Klarix not responding', text: 'Klarix cannot reach its own data service. Check whether the program is still running and restart it if this page does not recover. This page checks again automatically.' },
  },
}

const DE: Overrides = {
  ...STATUS,
  errors: {
    network: {
      unreachable: 'Klarix antwortet nicht. Starte das Programm neu, wenn das so bleibt.',
      timeout: 'Klarix hat nicht rechtzeitig geantwortet (Zeitüberschreitung).',
    },
    http: {
      '500': 'In Klarix ist ein Fehler aufgetreten (HTTP 500).',
      '502': 'Klarix ist gerade nicht erreichbar (HTTP 502).',
      '503': 'Klarix ist vorübergehend nicht verfügbar (HTTP 503).',
      '504': 'Klarix hat nicht rechtzeitig geantwortet (HTTP 504).',
    },
    codes: { network: { unreachable: 'Klarix antwortet nicht' }, internal_error: 'Interner Fehler' },
  },
  helper: { intro: { s1: { body: 'Klarix ist dein Haushaltsbuch auf diesem PC: Konten, Buchungen, Budgets und Sparziele an einem Ort. Diese kurze Tour zeigt dir die ersten Schritte.' } } },
  account: {
    settings: { about: { madeByDesc: 'Hobbyprojekt, läuft auf deinem PC' } },
    hints: { updateSlot: { body: 'Hier siehst du, ob eine neue Version bereitsteht, suchst nach Updates und startest die Installation. Nur Administratoren sehen diesen Bereich.' } },
  },
  anomalies: { hints: { intro: { body: 'Klarix erkennt ungewöhnlich hohe Ausgaben und teurer gewordene Abos. Alles wird lokal auf diesem PC berechnet, nichts geht an eine Cloud-KI.' } } },
  bank: {
    setup: { introAccess: 'Klarix legt das Konto an und holt danach sofort die Umsätze ab. Benutzername und PIN werden verschlüsselt auf diesem PC gespeichert.' },
    sync: { unknown: 'Die Synchronisation mit der Bank ist fehlgeschlagen. Es wird kein genauerer Grund genannt.' },
    hints: { credentials: { body: 'Benutzername und PIN deines Online-Bankings. Klarix speichert sie verschlüsselt auf diesem PC und nutzt sie nur für den Abruf deiner Umsätze.' } },
  },
  dialogs: { updates: { restart: { serverWork: 'In Klarix läuft noch etwas' } } },
  frame: { admin: { server: { sub: 'CPU, Arbeitsspeicher und Festplatten dieses PCs', statsFailed: 'Die Systemwerte konnten nicht geladen werden' } } },
}

const EN: Overrides = {
  ...STATUS,
  errors: {
    network: {
      unreachable: 'Klarix is not responding. Restart the program if this stays that way.',
      timeout: 'Klarix did not answer in time (timeout).',
    },
    http: {
      '500': 'An error occurred in Klarix (HTTP 500).',
      '502': 'Klarix is not reachable right now (HTTP 502).',
      '503': 'Klarix is temporarily unavailable (HTTP 503).',
      '504': 'Klarix did not answer in time (HTTP 504).',
    },
    codes: { network: { unreachable: 'Klarix not responding' }, internal_error: 'Internal error' },
  },
  helper: { intro: { s1: { body: 'Klarix is your household ledger on this PC: accounts, transactions, budgets and savings goals in one place. This short tour shows you the first steps.' } } },
  account: {
    settings: { about: { madeByDesc: 'A hobby project that runs on your PC' } },
    hints: { updateSlot: { body: 'Here you see whether a new version is available, check for updates and start the installation. Only administrators see this area.' } },
  },
  anomalies: { hints: { intro: { body: 'Klarix spots unusually high spending and subscriptions that got more expensive. Everything is calculated locally on this PC, nothing goes to a cloud AI.' } } },
  bank: {
    setup: { introAccess: 'Klarix creates the account and then fetches the transactions right away. Username and PIN are stored encrypted on this PC.' },
    sync: { unknown: 'The synchronisation with the bank failed. No more specific reason is given.' },
    hints: { credentials: { body: 'Username and PIN of your online banking. Klarix stores them encrypted on this PC and only uses them to fetch your transactions.' } },
  },
  dialogs: { updates: { restart: { serverWork: 'Something is still running in Klarix' } } },
  frame: { admin: { server: { sub: 'CPU, memory and disks of this PC', statsFailed: 'The system values could not be loaded' } } },
}

/** Switch the shared catalogues to the program's wording (deep merge over the loaded resources, both languages). */
export function applyDesktopTexts(): void {
  for (const [lng, table] of [['de', DE], ['en', EN]] as const) {
    for (const [ns, bundle] of Object.entries(table)) i18n.addResourceBundle(lng, ns, bundle, true, true)
  }
}
