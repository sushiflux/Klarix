import client from './client'

export interface RecurringTransaction {
  id:            number
  description:   string
  amount:        number
  type:          'Income' | 'Expense'
  categoryId:    number | null
  accountId:     number | null
  categoryName:  string | null
  categoryColor: string | null
  accountName:   string | null
  dayOfMonth:    number | null
  endDate:       string | null
  isActive:      boolean
  createdAt:     string
  // Pro Monat ("yyyy-MM") der tatsächliche Buchungstag, falls für diesen Monat eine passende
  // echte Transaktion gefunden wurde und ihr Tag vom festen dayOfMonth abweicht — der Kalender
  // zeigt den Eintrag in diesem Monat dann am echten Tag statt am geplanten.
  monthlyOverrides: Record<string, number>
}

export interface CreateRequest {
  description: string
  amount:      number
  type:        string
  categoryId:  number | null
  accountId:   number | null
  dayOfMonth:  number | null
  endDate:     string | null
  // Die Bank-Transaktion, aus der diese Regel erstellt wird — verhindert, dass genau diese
  // Buchung später fälschlich nochmal als "ausstehend" in die Kontostand-Prognose einfließt
  // (siehe DashboardService.GetRecurringForecastAsync).
  sourceTransactionId?: number | null
}

export interface RecurringSuggestion {
  pattern:             string
  description:         string
  amount:              number
  type:                'Income' | 'Expense'
  categoryId:          number | null
  categoryName:        string | null
  categoryColor:       string | null
  accountId:           number | null
  occurrences:         number
  suggestedDayOfMonth: number
  lastDate:            string
}

export const getAll  = ()        => client.get<RecurringTransaction[]>('/recurring-transactions').then(r => r.data)
export const create  = (req: CreateRequest) => client.post('/recurring-transactions', req)
export const toggle  = (id: number)         => client.patch(`/recurring-transactions/${id}/toggle`)
export const remove  = (id: number)         => client.delete(`/recurring-transactions/${id}`)

export const getSuggestions = () => client.get<RecurringSuggestion[]>('/recurring-transactions/suggestions').then(r => r.data)
export const dismissSuggestion = (pattern: string, amount: number) =>
  client.post('/recurring-transactions/suggestions/dismiss', { pattern, amount })
