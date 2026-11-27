export interface LoanResult {
  months: number
  totalRepayment: number
  totalInterest: number
}

/**
 * Month-by-month simulation of a loan with a fixed instalment. Returns null when there is nothing to compute (no amount or
 * instalment) or when the instalment never repays the loan within 100 years (it does not even cover the interest).
 */
export function simulateLoan(
  startBalance: number,
  monthly: number,
  annualRate: number,
  introRate?: number | null,
  introMonths?: number | null,
): LoanResult | null {
  if (monthly <= 0 || startBalance <= 0) return null
  let balance = startBalance
  let totalPaid = 0
  let month = 0
  const MAX = 1200

  while (balance > 0.005 && month < MAX) {
    month++
    const inIntro = introRate != null && introMonths != null && month <= introMonths
    const r = (inIntro ? introRate : annualRate) / 100 / 12
    const interest = balance * r
    const payment = Math.min(monthly, balance + interest)
    balance = Math.max(0, balance - (payment - interest))
    totalPaid += payment
  }

  if (month >= MAX) return null
  return { months: month, totalRepayment: totalPaid, totalInterest: totalPaid - startBalance }
}

/** First day of the month in which the loan is expected to be repaid, counted from `today` (YYYY-MM-DD). Null when it never is. */
export function payoffMonth(remaining: number, monthly: number, annualRate: number, today: string): Date | null {
  const result = simulateLoan(remaining, monthly, annualRate)
  if (!result) return null
  const [y, m] = today.split('-').map(Number)
  return new Date(y, m - 1 + result.months, 15)
}
