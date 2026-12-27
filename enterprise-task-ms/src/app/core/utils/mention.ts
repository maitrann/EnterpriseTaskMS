export interface TextPart { text: string; mention: boolean; }

/** The name being typed after the last "@" before the caret, or null when no mention is being written. */
export function mentionAt(text: string, caret: number): { start: number; query: string } | null {
  const match = /(?:^|\s)@([^\s@]{0,40}(?: [^\s@]{1,40}){0,3})$/u.exec(text.slice(0, caret));
  return match ? { start: caret - match[1].length - 1, query: match[1] } : null;
}

/** Splits a comment so the people it mentions can be highlighted. Joined together, the parts are the original text. */
export function mentionParts(text: string, names: string[]): TextPart[] {
  const known = [...new Set(names.filter(Boolean))].sort((first, second) => second.length - first.length)
    .map((name) => name.replace(/[.*+?^${}()|[\]\\]/g, '\\$&'));
  if (!known.length) return [{ text, mention: false }];
  return text.split(new RegExp(`(@(?:${known.join('|')}))`, 'u')).filter(Boolean)
    .map((part) => ({ text: part, mention: part.startsWith('@') && names.includes(part.slice(1)) }));
}

/** "vừa xong", "5 phút trước", then the date. */
export function timeAgo(value: string, now = Date.now()): string {
  const date = new Date(value);
  const minutes = Math.floor((now - date.getTime()) / 60_000);
  if (minutes >= 0 && minutes < 1) return 'vừa xong';
  if (minutes >= 0 && minutes < 60) return `${minutes} phút trước`;
  if (minutes >= 0 && minutes < 1440) return `${Math.floor(minutes / 60)} giờ trước`;
  const two = (part: number) => String(part).padStart(2, '0');
  return `${two(date.getDate())}/${two(date.getMonth() + 1)}/${date.getFullYear()} ${two(date.getHours())}:${two(date.getMinutes())}`;
}

export function initials(name: string | null | undefined): string {
  const words = (name ?? '').trim().split(/\s+/).filter(Boolean);
  if (!words.length) return '?';
  return (words.length === 1 ? words[0].slice(0, 2) : words[0][0] + words.at(-1)![0]).toLocaleUpperCase('vi');
}
