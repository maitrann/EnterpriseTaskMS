/** Local calendar days as yyyy-MM-dd, the format of the API; never through UTC. */
export function isoDay(date: Date): string {
  return `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, '0')}-${String(date.getDate()).padStart(2, '0')}`;
}

export const isMonth = (value: string | null | undefined): value is string => /^\d{4}-(0[1-9]|1[0-2])$/.test(value ?? '');

export function shiftMonth(month: string, by: number): string {
  const [year, index] = month.split('-').map(Number);
  return isoDay(new Date(year, index - 1 + by, 1)).slice(0, 7);
}

/** Whole weeks, Monday first, that cover the month. */
export function monthDays(month: string): Date[] {
  const [year, index] = month.split('-').map(Number);
  const lead = (new Date(year, index - 1, 1).getDay() + 6) % 7;
  const length = new Date(year, index, 0).getDate();
  return Array.from({ length: Math.ceil((lead + length) / 7) * 7 }, (_, day) => new Date(year, index - 1, 1 - lead + day));
}