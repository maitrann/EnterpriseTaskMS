/** Role names shown to people, most privileged first. The database keeps the codes. */
export const ROLE_LABELS: Record<string, string> = {
  admin: 'Quản trị viên',
  director: 'Giám đốc',
  manager: 'Trưởng phòng',
  employee: 'Nhân viên',
  watcher: 'Người theo dõi'
};

/** The highest role of a comma-separated role list, in words. */
export function primaryRoleLabel(roles: string | null | undefined): string {
  const codes = (roles ?? '').split(',').map((code) => code.trim());
  const known = Object.keys(ROLE_LABELS).find((code) => codes.includes(code));
  return known ? ROLE_LABELS[known] : codes[0] || 'Người xem';
}
