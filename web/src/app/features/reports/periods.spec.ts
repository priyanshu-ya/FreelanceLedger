import { recentMonths, recentYears } from './periods';

describe('report periods', () => {
  it('counts months back across a year boundary', () => {
    expect(recentMonths('2026-02-01', 3).map((m) => m.key)).toEqual(['2026-02', '2026-01', '2025-12']);
  });

  it('starts the financial year in April', () => {
    expect(recentYears('2026-03-31', 2).map((y) => y.key)).toEqual(['2025-26', '2024-25']);
    expect(recentYears('2026-04-01', 1)[0].key).toBe('2026-27');
    expect(recentYears('2099-05-01', 1)[0].key).toBe('2099-00');
  });
});
