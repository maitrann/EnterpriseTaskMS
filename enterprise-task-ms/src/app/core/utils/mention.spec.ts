import { describe, expect, it } from 'vitest';

import { initials, mentionAt, mentionParts, timeAgo } from './mention';

describe('mentions', () => {
  it('finds the name being typed, but not an email address', () => {
    expect(mentionAt('Chào @Vũ Ng', 11)).toEqual({ start: 5, query: 'Vũ Ng' });
    expect(mentionAt('@', 1)).toEqual({ start: 0, query: '' });
    expect(mentionAt('gửi an@congty.vn', 16)).toBeNull();
    expect(mentionAt('Chào @Vũ rồi xuống dòng\n', 24)).toBeNull();
  });

  it('highlights whole names and keeps the text unchanged', () => {
    const text = 'Nhờ @Vũ Ngọc Anh và @Vũ xem <b>(@Lạ)</b>';
    const parts = mentionParts(text, ['Vũ', 'Vũ Ngọc Anh']);
    expect(parts.map((part) => part.text).join('')).toBe(text);
    expect(parts.filter((part) => part.mention).map((part) => part.text)).toEqual(['@Vũ Ngọc Anh', '@Vũ']);
  });

  it('writes short times and initials', () => {
    const now = new Date(2026, 11, 27, 10, 0).getTime();
    expect([30, 5 * 60, 3 * 3600].map((seconds) => timeAgo(new Date(now - seconds * 1000).toISOString(), now))).toEqual(['vừa xong', '5 phút trước', '3 giờ trước']);
    expect(timeAgo(new Date(2026, 11, 17, 15, 3).toISOString(), now)).toBe('17/12/2026 15:03');
    expect([initials('Nguyễn Minh Quân'), initials('Đạt'), initials(null)]).toEqual(['NQ', 'ĐẠ', '?']);
  });
});
