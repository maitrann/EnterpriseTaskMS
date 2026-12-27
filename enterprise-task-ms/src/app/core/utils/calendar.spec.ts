import { describe, expect, it } from 'vitest';

import { isMonth, isoDay, monthDays, shiftMonth } from './calendar';
import { labelClass } from './task-label';

describe('calendar', () => {
  it('covers a month with whole weeks that start on Monday', () => {
    const days = monthDays('2026-12');
    expect([days.length, isoDay(days[0]), isoDay(days.at(-1)!)]).toEqual([35, '2026-11-30', '2027-01-03']);
    expect(monthDays('2027-02')).toHaveLength(28);
  });

  it('moves across the year and rejects anything that is not a month', () => {
    expect([shiftMonth('2026-12', 1), shiftMonth('2027-01', -1)]).toEqual(['2027-01', '2026-12']);
    expect(['2026-12', '2026-13', 'abc', null].map(isMonth)).toEqual([true, false, false, false]);
  });

  it('gives a label the same colour however it is typed', () => {
    expect(labelClass(' Khách hàng')).toBe(labelClass('khách hàng'));
    expect(labelClass('Hợp đồng')).toMatch(/^label-[0-5]$/);
  });
});