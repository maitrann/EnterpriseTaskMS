import { TaskMemberOption } from '../models/task-form.model';
import { fold, hasMarks } from './fold';

/** What one sentence says about a new task. Anything unclear is asked or left in the title, never guessed. */
export interface QuickTask {
  title: string;
  /** yyyy-MM-dd */
  dueDate?: string;
  priorityId?: number;
  urgencyLevel?: string;
  assignee?: TaskMemberOption;
  /** People who may be meant; the writer chooses. */
  choices: TaskMemberOption[];
  notes: string[];
}

interface Word { raw: string; lower: string; folded: string; used: boolean; }

const WEEKDAYS: Record<string, number> = { '2': 1, hai: 1, '3': 2, ba: 2, '4': 3, tư: 3, '5': 4, năm: 4, '6': 5, sáu: 5, '7': 6, bảy: 6 };
const DATE_LEADS = ['trước', 'hạn', 'chót', 'vào', 'đến', 'ngày', 'trong', 'là'];
const TITLES = ['anh', 'chị', 'em', 'bạn'];
const MAX_NAME_WORDS = 5;

export function parseQuickTask(text: string, users: TaskMemberOption[], today: Date): QuickTask {
  const words: Word[] = text.normalize('NFC').trim().split(/\s+/).filter(Boolean).map((raw) => {
    const core = raw.replace(/^[^\p{L}\p{N}]+|[^\p{L}\p{N}]+$/gu, '');
    return { raw, lower: core.toLowerCase(), folded: fold(core), used: false };
  });
  // Without a single mark the whole sentence was typed that way, so words are compared without them too.
  const unmarked = !hasMarks(text);
  const same = (word: Word | undefined, wanted: string) => !!word && !word.used && (word.lower === wanted || (unmarked && word.folded === fold(wanted)));
  const at = (index: number, phrase: string) => phrase.split(' ').every((wanted, offset) => same(words[index + offset], wanted));
  const use = (from: number, count: number) => { for (let i = from; i < from + count; i++) words[i].used = true; };
  const last = (index: number) => words.slice(index + 1).every((word) => word.used);
  const pauseAfter = (index: number) => last(index) || /[,;.!]$/.test(words[index].raw);
  const result: QuickTask = { title: '', choices: [], notes: [] };

  const peopleAt = (index: number): { people: TaskMemberOption[]; count: number } => {
    for (let count = Math.min(MAX_NAME_WORDS, words.length - index); count > 0; count--) {
      const part = words.slice(index, index + count);
      if (part.some((word) => word.used || !word.lower)) continue;
      const people = users.filter((user) => {
        const name = user.label.normalize('NFC').toLowerCase().split(/\s+/).slice(-count);
        return name.length === count && part.every((word, i) => word.lower === name[i] || (!hasMarks(word.lower) && word.folded === fold(name[i])));
      });
      if (people.length) return { people, count };
    }
    return { people: [], count: 0 };
  };
  const readPerson = () => {
    for (let i = 0; i < words.length; i++) {
      const lead = words[i].raw.startsWith('@') ? 0 : at(i, 'giao cho') ? 2 : at(i, 'giao') || at(i, 'nhờ') ? 1 : -1;
      if (lead < 0) continue;
      const start = i + lead + (lead && TITLES.some((title) => same(words[i + lead], title)) && peopleAt(i + lead + 1).count ? 1 : 0);
      const { people, count } = peopleAt(start);
      if (people.length) {
        if (people.length === 1) result.assignee = people[0]; else result.choices = people;
        use(i, start - i + count);
        return;
      }
      if (lead !== 1 && words[start]) {
        result.notes.push(`Không thấy "${words[start].raw.replace(/^@|[,;.!]$/g, '')}" trong danh sách bạn giao được.`);
        return;
      }
    }
    // "Gửi báo cáo cho Quân": Quân may receive it or do it. Ask, and leave the words where they are.
    for (let i = 0; i < words.length - 1; i++) {
      if (!same(words[i], 'cho')) continue;
      const start = i + 1 + (TITLES.some((title) => same(words[i + 1], title)) && peopleAt(i + 2).count ? 1 : 0);
      const { people, count } = peopleAt(start);
      if (people.length) { result.choices = people; for (let j = i; j < start + count; j++) asked.add(j); return; }
    }
  };
  const asked = new Set<number>();

  const day = (offset: number) => new Date(today.getFullYear(), today.getMonth(), today.getDate() + offset);
  const sinceMonday = (today.getDay() + 6) % 7;
  const exact = (date: number, month: number, year: number) => {
    const value = new Date(year, month - 1, date);
    return value.getMonth() === month - 1 && value.getDate() === date ? value : null;
  };
  /** Reads a date that starts at this word: the day and how many words it takes. */
  const dateAt = (i: number): [Date, number] | null => {
    const word = words[i], previous = words[i - 1];
    for (const phrase of ['hôm nay', 'sáng nay', 'chiều nay', 'tối nay']) if (at(i, phrase)) return [day(0), 2];
    for (const phrase of ['ngày mai', 'sáng mai', 'chiều mai', 'tối mai']) if (at(i, phrase)) return [day(1), 2];
    for (const phrase of ['ngày mốt', 'ngày kia']) if (at(i, phrase)) return [day(2), 2];
    // Mai is also a name and a flower.
    if (word.raw.startsWith('mai') && same(word, 'mai') && !asked.has(i) && (i === 0 || pauseAfter(i)) && !['cho', 'hoa', 'cây', ...TITLES].some((lead) => same(previous, lead))) return [day(1), 1];

    let weekday: number | undefined, count = 2;
    if (same(word, 'thứ') && !same(previous, 'lần') && !same(previous, 'người')) {
      weekday = Object.entries(WEEKDAYS).find(([name]) => same(words[i + 1], name))?.[1];
    } else if (at(i, 'chủ nhật')) weekday = 7;
    if (weekday) {
      if (at(i + count, 'tuần sau') || at(i + count, 'tuần tới')) return [day(weekday - sinceMonday + 6), count + 2];
      if (at(i + count, 'tuần này')) return [day(weekday - sinceMonday - 1), count + 2];
      if (same(words[i + count], 'này')) count++;
      const ahead = weekday - sinceMonday - 1;
      return [day(ahead > 0 ? ahead : ahead + 7), count]; // the next one; today's name means a week from now
    }
    if (at(i, 'cuối tháng sau')) return [new Date(today.getFullYear(), today.getMonth() + 2, 0), 3];
    if (at(i, 'cuối tháng')) return [new Date(today.getFullYear(), today.getMonth() + 1, 0), same(words[i + 2], 'này') ? 3 : 2];
    if (at(i, 'đầu tuần sau')) return [day(7 - sinceMonday), 3];

    const amount = /^\d{1,3}$/.test(word.lower) ? Number(word.lower) : 0;
    if (amount && at(i + 1, 'ngày nữa')) return [day(amount), 3];
    if (amount && at(i + 1, 'tuần nữa')) return [day(amount * 7), 3];
    if (amount && same(previous, 'trong') && same(words[i + 1], 'ngày')) return [day(amount), 2];

    const written = /^(\d{1,2})[/-](\d{1,2})(?:[/-](\d{4}))?$/.exec(word.lower);
    // "Xong 1/2 báo cáo" is a half, not the first of February.
    if (written && (written[3] || pauseAfter(i) || /^\d\d.\d\d$/.test(word.lower) || DATE_LEADS.some((lead) => same(previous, lead)))) {
      const [date, month] = [Number(written[1]), Number(written[2])], year = Number(written[3] ?? today.getFullYear());
      let value = exact(date, month, year);
      if (value && !written[3] && value < day(0)) value = exact(date, month, year + 1);
      return value && [value, 1];
    }
    if (same(word, 'ngày') && /^\d{1,2}$/.test(words[i + 1]?.lower ?? '')) {
      const date = Number(words[i + 1].lower);
      if (same(words[i + 2], 'tháng') && /^\d{1,2}$/.test(words[i + 3]?.lower ?? '')) {
        const month = Number(words[i + 3].lower), value = exact(date, month, today.getFullYear());
        const next = value && value < day(0) ? exact(date, month, today.getFullYear() + 1) : value;
        return next && [next, 4];
      }
      for (let ahead = 0; date >= 1 && date <= 31 && ahead < 3; ahead++) {
        const first = new Date(today.getFullYear(), today.getMonth() + ahead, 1), value = exact(date, first.getMonth() + 1, first.getFullYear());
        if (value && value >= day(0)) return [value, 2];
      }
    }
    return null;
  };
  const readDate = () => {
    for (let i = 0; i < words.length; i++) {
      if (words[i].used) continue;
      const found = dateAt(i);
      if (!found) continue;
      const [value, count] = found;
      result.dueDate = [value.getFullYear(), value.getMonth() + 1, value.getDate()].map((part) => String(part).padStart(2, '0')).join('-');
      if (value < day(0)) result.notes.push('Ngày này đã qua, bạn xem lại hạn xử lý.');
      use(i, count);
      for (let j = i - 1; j >= 0 && DATE_LEADS.some((lead) => same(words[j], lead)); j--) use(j, 1);
      return;
    }
    if (words.some((_, i) => at(i, 'tuần sau') || at(i, 'tuần tới'))) result.notes.push('Chưa rõ ngày nào trong tuần sau, bạn chọn hạn xử lý nhé.');
  };

  const readPriority = () => {
    const levels: Array<[string, number, string]> = [
      ['không gấp', 1, 'low'], ['ưu tiên thấp', 1, 'low'], ['ưu tiên trung bình', 2, 'medium'], ['ưu tiên cao', 3, 'high'],
      ['rất gấp', 4, 'critical'], ['khẩn cấp', 4, 'critical'], ['gấp', 3, 'high'], ['khẩn', 3, 'high'], ['asap', 3, 'high']
    ];
    for (const [phrase, priorityId, urgencyLevel] of levels) {
      const count = phrase.split(' ').length;
      for (let i = 0; i < words.length; i++) {
        if (!at(i, phrase)) continue;
        // "Gấp đôi" multiplies, and unmarked "gap" in the middle is usually "gặp".
        if (count === 1 && (same(words[i + 1], 'đôi') || /^\d/.test(words[i + 1]?.lower ?? '') || (unmarked && !pauseAfter(i)))) continue;
        use(i, count);
        Object.assign(result, { priorityId, urgencyLevel });
        return;
      }
    }
  };

  readPerson();
  readDate();
  readPriority();
  const title = words.filter((word) => !word.used).map((word) => word.raw).join(' ').replace(/^[\s,;.\-–:]+|[\s,;\-–:]+$/gu, '').replace(/([,;])(\s*[,;])+/g, '$1');
  result.title = title.charAt(0).toLocaleUpperCase('vi') + title.slice(1);
  return result;
}
