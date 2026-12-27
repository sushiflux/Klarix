import type { DashboardData } from '../api/dashboard'
import type { AccountSummary } from '../api/accounts'
import type { Goal } from '../api/goals'
import type { Debt } from '../api/debts'
import type { Anomaly } from '../api/anomalies'

export const MOCK_DASHBOARD_DATA: DashboardData = {
  balance: 1247.38,
  income: 2850.00,
  expenses: 1602.62,
  incomeYtd: 22800.00,
  expensesYtd: 13210.50,
  recurringForecast: -245.50,
  categorySpending: [
    { id: 1, name: 'Lebensmittel',  color: '#16a34a', amount: 387.40, children: [] },
    { id: 2, name: 'Miete & Nebenk.', color: '#6366f1', amount: 780.00, children: [] },
    { id: 3, name: 'Transport',     color: '#d97706', amount: 143.20, children: [] },
    { id: 4, name: 'Freizeit',      color: '#ec4899', amount: 251.90, children: [
      { id: 41, name: 'Steam', color: '#1b2838', amount: 129.90 },
      { id: 42, name: 'Kino',  color: '#ec4899', amount: 82.00 },
    ] },
    { id: 5, name: 'Versicherungen',color: '#64748b', amount: 80.12,  children: [] },
  ],
  categoryTrend: {
    labels: ['Mär', 'Apr', 'Mai'],
    series: [
      { id: 2, name: 'Miete & Nebenk.', color: '#6366f1', parentId: null, parentName: null, amounts: [260, 260, 260] },
      { id: 1, name: 'Lebensmittel', color: '#16a34a', parentId: null, parentName: null, amounts: [141.2, 118.9, 127.3] },
      { id: 3, name: 'Transport', color: '#d97706', parentId: null, parentName: null, amounts: [61.4, 23.6, 58.2] },
      { id: 41, name: 'Steam', color: '#1b2838', parentId: 4, parentName: 'Freizeit', amounts: [59.9, 0, 70] },
      { id: 42, name: 'Kino', color: '#ec4899', parentId: 4, parentName: 'Freizeit', amounts: [24, 40, 18] },
      { id: 5, name: 'Versicherungen', color: '#64748b', parentId: null, parentName: null, amounts: [26.7, 26.71, 26.71] },
      { id: 4, name: 'Freizeit', color: '#ec4899', parentId: null, parentName: null, amounts: [20, 10, 10] },
    ],
  },
  trend: [
    { label: 'Jun', income: 2300, expenses: 1920 },
    { label: 'Jul', income: 2500, expenses: 2050 },
    { label: 'Aug', income: 2600, expenses: 1730 },
    { label: 'Sep', income: 2700, expenses: 1980 },
    { label: 'Okt', income: 2550, expenses: 1660 },
    { label: 'Nov', income: 2750, expenses: 2200 },
    { label: 'Dez', income: 2400, expenses: 1850 },
    { label: 'Jan', income: 2850, expenses: 2100 },
    { label: 'Feb', income: 2850, expenses: 1420 },
    { label: 'Mär', income: 2850, expenses: 1780 },
    { label: 'Apr', income: 3200, expenses: 1560 },
    { label: 'Mai', income: 2850, expenses: 1602 },
  ],
  recentTransactions: [
    { id: 1001, description: 'REWE Supermarkt',    amount: 67.43, date: '2026-05-15', type: 'Expense', category: { name: 'Lebensmittel',  color: '#16a34a', icon: 'shopping_cart' } },
    { id: 1002, description: 'Gehalt Mai',          amount: 2850,  date: '2026-05-01', type: 'Income',  category: { name: 'Einkommen',     color: '#6366f1', icon: 'work'          } },
    { id: 1003, description: 'Spotify Premium',     amount: 9.99,  date: '2026-05-01', type: 'Expense', category: { name: 'Freizeit',      color: '#ec4899', icon: 'music_note'    } },
    { id: 1004, description: 'Tankstelle Shell',    amount: 58.20, date: '2026-05-14', type: 'Expense', category: { name: 'Transport',     color: '#d97706', icon: 'directions_car'} },
    { id: 1005, description: 'Freelance Rechnung',  amount: 350,   date: '2026-05-10', type: 'Income',  category: { name: 'Einkommen',     color: '#6366f1', icon: 'work'          } },
  ],
  budgetProgress: [
    { categoryName: 'Lebensmittel',   categoryColor: '#16a34a', planned: 400, actual: 387.40, children: [] },
    { categoryName: 'Freizeit',       categoryColor: '#ec4899', planned: 200, actual: 211.90, children: [
      { id: 41, name: 'Steam', color: '#1b2838', amount: 129.90 },
      { id: 42, name: 'Kino',  color: '#ec4899', amount: 82.00 },
    ] },
    { categoryName: 'Transport',      categoryColor: '#d97706', planned: 150, actual: 143.20, children: [] },
  ],
}

export const MOCK_ACCOUNTS: AccountSummary[] = [
  {
    account: { id: 101, userId: 1, name: 'Girokonto DKB', type: 'Girokonto',
               color: '#6366f1', isDefault: true, currentBalance: 500 },
    balance: 747.38,
    isBankLinked: false,
  },
  {
    account: { id: 102, userId: 1, name: 'Tagesgeld ING', type: 'Tagesgeld',
               color: '#16a34a', isDefault: false, currentBalance: 5000 },
    balance: 2800.00,
    isBankLinked: false,
  },
  {
    account: { id: 103, userId: 1, name: 'Depot Scalable', type: 'Depot',
               color: '#f59e0b', isDefault: false, currentBalance: 8500 },
    balance: 1243.50,
    isBankLinked: false,
  },
]

export const MOCK_GOALS: Goal[] = [
  { id: 201, name: 'Notgroschen',    targetAmount: 6000, currentAmount: 3850,
    deadline: '2026-12-31', color: '#6366f1', icon: 'savings',
    notes: '3 Monatsgehälter', accountId: 102, createdAt: '2026-01-01T00:00:00' },
  { id: 202, name: 'E-Bike Trek',    targetAmount: 1200, currentAmount: 720,
    deadline: '2026-08-01', color: '#16a34a', icon: 'directions_car',
    notes: '',               createdAt: '2026-02-15T00:00:00' },
  { id: 203, name: 'Urlaub Japan',   targetAmount: 3500, currentAmount: 1100,
    deadline: '2027-03-01', color: '#ec4899', icon: 'flight',
    notes: '3 Wochen Tokyo/Kyoto', accountId: 101, createdAt: '2026-03-01T00:00:00' },
]

export const MOCK_ANOMALIES: Anomaly[] = [
  { type: 'CategorySpike', title: 'Ungewöhnliche Ausgaben bei „Lebensmittel“',
    description: 'Diesen Monat 412,50 € in „Lebensmittel“ — höher als der Durchschnitt der letzten 6 Monate (245,80 €).',
    oldAmount: 245.80, newAmount: 412.50, categoryId: 4, detectedAt: '2026-08-27T00:00:00',
    kind: 'category_spike_up', categoryName: 'Lebensmittel', subscriptionName: null, percent: 67.8, historyMonths: 6, period: '2026-08' },
  { type: 'SubscriptionPriceIncrease', title: '„Netflix“ ist teurer geworden',
    description: 'Zuletzt 17,99 € abgebucht statt der erwarteten 12,99 € — eine Steigerung um 39%.',
    oldAmount: 12.99, newAmount: 17.99, categoryId: 9, detectedAt: '2026-08-20T00:00:00',
    kind: 'subscription_price_increase', categoryName: 'Unterhaltung', subscriptionName: 'Netflix', percent: 38.5, historyMonths: null, period: null },
]

export const MOCK_DEBTS: Debt[] = [
  { id: 301, name: 'Autokredit', originalAmount: 12000, remainingAmount: 7430,
    interestRate: 3.9, introInterestRate: null, introMonths: null,
    monthlyPayment: 280, startDate: '2024-07-01', notes: null,
    color: '#dc2626', lenderId: null, lender: null, accountId: 101, createdAt: '2024-07-01T00:00:00' },
  { id: 302, name: 'Ratenkredit IKEA', originalAmount: 1500, remainingAmount: 620,
    interestRate: 0, introInterestRate: null, introMonths: null,
    monthlyPayment: 125, startDate: '2025-10-01', notes: '0 % bis Okt 2026',
    color: '#d97706', lenderId: null, lender: null, createdAt: '2025-10-01T00:00:00' },
]
