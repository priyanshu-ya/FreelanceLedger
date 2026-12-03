const monthName = new Intl.DateTimeFormat('en-IN', { month: 'long', year: 'numeric', timeZone: 'UTC' });

export interface PeriodChoice { key: string; label: string; }

/** The month containing `today` (yyyy-mm-dd) and the ones before it, newest first. */
export function recentMonths(today: string, count = 36): PeriodChoice[] {
  const [year, month] = today.split('-').map(Number);
  return Array.from({ length: count }, (_, back) => {
    const date = new Date(Date.UTC(year, month - 1 - back, 1));
    return { key: date.toISOString().slice(0, 7), label: monthName.format(date) };
  });
}

/** Indian financial years run from April to March. Newest first. */
export function recentYears(today: string, count = 8): PeriodChoice[] {
  const [year, month] = today.split('-').map(Number);
  const current = month >= 4 ? year : year - 1;
  return Array.from({ length: count }, (_, back) => {
    const start = current - back;
    const key = `${start}-${String((start + 1) % 100).padStart(2, '0')}`;
    return { key, label: 'FY ' + key };
  });
}
