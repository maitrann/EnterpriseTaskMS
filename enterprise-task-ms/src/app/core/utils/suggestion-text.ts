import { SuggestionReason, TaskRiskLevel } from '../models/task-suggestion.model';

const URGENCY = ['thấp', 'trung bình', 'cao', 'khẩn cấp'];
const WORDS: Record<string, (value: number) => string> = {
  // Risk
  overdue: (days) => (days ? `Đã trễ ${days} ngày` : 'Đang ở trạng thái quá hạn'),
  dueSoon: (days) => (days ? `Chỉ còn ${days} ngày` : 'Hạn là hôm nay'),
  behind: (percent) => `Đã qua ${percent}% thời gian mà tiến độ chưa theo kịp`,
  blocked: (count) => `Còn phải chờ ${count} việc khác`,
  blockedPastDeadline: (count) => `${count} việc phải chờ có hạn muộn hơn việc này`,
  unassigned: () => 'Chưa có người xử lý',
  onHold: () => 'Đang tạm dừng',
  extended: (count) => `Đã gia hạn ${count} lần`,
  busyAssignee: (count) => `Người xử lý còn ${count} việc khác đến hạn trước hoặc cùng ngày`,
  noDeadline: () => 'Chưa đặt hạn nên chưa đánh giá được',
  // Assignee
  openTasks: (count) => (count ? `Đang có ${count} việc` : 'Đang không có việc nào'),
  overdueTasks: (count) => `${count} việc đang trễ`,
  dueAround: (count) => `${count} việc đến hạn gần ngày này`,
  sameTypeDone: (count) => `Đã xong ${count} việc cùng loại`,
  onTimeRate: (percent) => `${percent}% xong đúng hạn`,
  // Priority
  daysLeft: (days) => (days ? `Còn ${days} ngày` : 'Hạn là hôm nay'),
  urgency: (level) => `Độ khẩn ${URGENCY[level] ?? ''}`.trim(),
  waitingTasks: (count) => `${count} việc khác đang chờ việc này`
};

/** A reason this version does not know is left out rather than shown as a code. */
export const suggestionText = (reasons: SuggestionReason[]) =>
  reasons.map((reason) => WORDS[reason.code]?.(reason.value ?? 0)).filter((text): text is string => !!text);

export const RISK_LABELS: Record<TaskRiskLevel, string> = {
  high: 'Nguy cơ trễ cao', medium: 'Có thể trễ', low: 'Chưa thấy dấu hiệu trễ', unknown: 'Chưa đánh giá được', finished: ''
};
