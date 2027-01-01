import { describe, expect, it } from 'vitest';

import { TaskMemberOption } from '../models/task-form.model';
import { fold } from './fold';
import { parseQuickTask } from './quick-task';

const person = (id: string, label: string): TaskMemberOption => ({ id, label, role: '', departmentId: 1 });
const people = [person('quan', 'Nguyễn Minh Quân'), person('mai', 'Phạm Hoàng Mai'), person('ha', 'Lê Thu Hà'), person('ha2', 'Trần Ngọc Hà')];
/** Friday. */
const today = new Date(2027, 0, 1);
const read = (text: string) => ({ dueDate: undefined, assignee: undefined, ...parseQuickTask(text, people, today) });

describe('fold', () => {
  it('removes marks in both ways of writing them', () => {
    expect(fold('Đối Chiếu Nợ')).toBe('doi chieu no');
    expect(fold('Báo'.normalize('NFD'))).toBe('bao');
  });
});

describe('parseQuickTask', () => {
  it('reads person, day and priority, and keeps the rest as the title', () => {
    expect(read('soạn hợp đồng thuê xe, giao cho Quân trước thứ 4, gấp')).toMatchObject(
      { title: 'Soạn hợp đồng thuê xe', assignee: people[0], dueDate: '2027-01-06', priorityId: 3, urgencyLevel: 'high', choices: [], notes: [] });
  });

  it('understands a sentence typed without marks', () => {
    expect(read('soan hop dong giao cho minh quan thu 4 tuan sau gap')).toMatchObject({ title: 'Soan hop dong', assignee: people[0], dueDate: '2027-01-06', priorityId: 3 });
  });

  it.each([
    ['Họp hôm nay', '2027-01-01'], ['Họp ngày mai', '2027-01-02'], ['Họp mai', '2027-01-02'], ['Họp ngày mốt', '2027-01-03'],
    ['Họp thứ 2', '2027-01-04'], ['Họp thứ sáu', '2027-01-08'], ['Họp chủ nhật', '2027-01-03'], ['Họp thứ hai tuần sau', '2027-01-04'],
    ['Họp thứ 6 tuần sau', '2027-01-08'], ['Họp thứ 7 tuần này', '2027-01-02'], ['Họp 3 ngày nữa', '2027-01-04'], ['Họp trong 5 ngày', '2027-01-06'],
    ['Họp 2 tuần nữa', '2027-01-15'], ['Họp cuối tháng', '2027-01-31'], ['Họp cuối tháng sau', '2027-02-28'], ['Họp đầu tuần sau', '2027-01-04'],
    ['Họp 15/2', '2027-02-15'], ['Họp 31/12/2027', '2027-12-31'], ['Họp 31/12', '2027-12-31'], ['Họp ngày 20', '2027-01-20'], ['Họp hạn chót là ngày 5 tháng 3', '2027-03-05']
  ])('%s', (text, dueDate) => { expect(read(text)).toMatchObject({ title: 'Họp', dueDate, notes: [] }); });

  it('takes a day that already went by this year as next year, and warns when the week is fixed', () => {
    expect(parseQuickTask('Họp 5/1', people, new Date(2027, 5, 1)).dueDate).toBe('2028-01-05');
    expect(read('Họp thứ 2 tuần này')).toMatchObject({ dueDate: '2026-12-28', notes: [expect.stringContaining('đã qua')] });
    expect(parseQuickTask('Họp ngày 31', people, new Date(2027, 1, 10)).dueDate).toBe('2027-03-31');
  });

  it.each([
    'Hoàn thành 1/2 báo cáo', 'Họp 31/2', 'Sơ kết lần thứ hai', 'Mua hoa mai', 'Tuyển 3 ngày công', 'Chỉnh bản in 45/60'
  ])('does not see a date in "%s"', (text) => { expect(read(text)).toMatchObject({ title: text, dueDate: undefined }); });

  it('tells Mai the person from tomorrow', () => {
    expect(read('Gọi khách hàng giao cho Mai')).toMatchObject({ title: 'Gọi khách hàng', assignee: people[1], dueDate: undefined });
    expect(read('Gọi khách hàng, giao cho chị Mai ngày mai')).toMatchObject({ title: 'Gọi khách hàng', assignee: people[1], dueDate: '2027-01-02' });
    expect(read('Gửi quà cho Mai')).toMatchObject({ title: 'Gửi quà cho Mai', dueDate: undefined, choices: [people[1]] });
  });

  it('asks instead of guessing who is meant', () => {
    expect(read('Gửi báo cáo cho Quân thứ 4')).toMatchObject({ title: 'Gửi báo cáo cho Quân', assignee: undefined, choices: [people[0]], dueDate: '2027-01-06' });
    expect(read('Kiểm kho @Hà')).toMatchObject({ title: 'Kiểm kho', assignee: undefined, choices: [people[2], people[3]] });
    expect(read('Kiểm kho @Thu Hà')).toMatchObject({ title: 'Kiểm kho', assignee: people[2], choices: [] });
    expect(read('Kiểm kho giao cho Tuấn')).toMatchObject({ title: 'Kiểm kho giao cho Tuấn', assignee: undefined, notes: [expect.stringContaining('"Tuấn"')] });
    expect(read('Giao hàng cho khách')).toMatchObject({ title: 'Giao hàng cho khách', choices: [], notes: [] });
    expect(read('Họp tuần sau')).toMatchObject({ title: 'Họp tuần sau', dueDate: undefined, notes: [expect.stringContaining('tuần sau')] });
  });

  it('reads urgency, not look-alikes', () => {
    expect(read('Sửa máy in, khẩn cấp')).toMatchObject({ title: 'Sửa máy in', priorityId: 4, urgencyLevel: 'critical' });
    expect(read('Sửa máy in không gấp')).toMatchObject({ title: 'Sửa máy in', priorityId: 1 });
    expect(read('Gặp khách hàng').priorityId).toBeUndefined();
    expect(read('gap khach hang').priorityId).toBeUndefined();
    expect(read('Tăng ngân sách gấp đôi').priorityId).toBeUndefined();
  });

  it('survives empty and odd input', () => {
    expect(read('   ')).toMatchObject({ title: '', choices: [], notes: [] });
    expect(read('thứ')).toMatchObject({ title: 'Thứ' });
    expect(read('@')).toMatchObject({ title: '@' });
    expect(read('ngày mai')).toMatchObject({ title: '', dueDate: '2027-01-02' });
  });
});
