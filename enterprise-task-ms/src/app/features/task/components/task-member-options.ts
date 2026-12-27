import { TaskDepartmentOption, TaskMemberOption } from '../../../core/models/task-form.model';
import { EntityId } from '../../../core/models/common-id.model';
import { CustomSelectOption } from '../../../shared/ui/custom-select/custom-select.component';

/** Work may go to another department, so everyone is offered; people of the task's department come first. */
export function memberOptions(
  users: TaskMemberOption[], departmentId: number | null | undefined, departments: TaskDepartmentOption[]
): CustomSelectOption<EntityId>[] {
  const outside = (user: TaskMemberOption) => Number(!!departmentId && user.departmentId !== departmentId);

  return [...users].sort((first, second) => outside(first) - outside(second)).map((user) => ({
    value: user.id,
    label: user.label,
    description: [user.role, user.departmentName ?? departments.find((item) => item.id === user.departmentId)?.label]
      .filter(Boolean).join(' · ')
  }));
}