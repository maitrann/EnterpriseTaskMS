# Enterprise Task MS Frontend

Angular frontend for the Enterprise Task Management System. The app focuses on internal task operations: dashboard monitoring, Kanban-style task management, task details, subtasks, project progress, departments, and inter-department requests.

## Stack

- Angular
- Angular Router
- HttpClient with JWT interceptor
- Angular signals for local reactive state
- Route guards for authenticated pages
- Mock data sources for UI development without the backend

Note: NgRx packages are present and a small reducer exists, but the main application state currently uses Angular services and signals. Do not emphasize NgRx in portfolio descriptions unless the store/effects are expanded later.

## Demo Flow

1. Sign in with a configured Supabase Auth account linked to an active application profile and roles.
2. Review dashboard cards for workload, deadline warnings, and task distribution.
3. Open the task board and filter by workflow status groups.
4. Open a task detail drawer to update assignee, add feedback, manage subtasks, request extensions, or complete/cancel a task.
5. Open Projects to see task progress grouped by project.
6. Open Departments and Inter-department Requests to review operational views.

## Mock Fixture Credentials

- Email: `admin@etms.local`
- Password: `Admin@123`

Additional mock users use `Mock@123`. These are fixture values only: `AuthService.login()` calls the real API and has no offline mock login fallback. Use a configured Supabase Auth account/profile for authentication.

Admin routes `/admin/users` and `/admin/departments` use PrimeNG controls and `adminGuard`. User pagination is server-side; department-table pagination is local. General task edit now loads detail and confirms API persistence before closing, with Vietnamese loading/error feedback. See [P1-04 progress](../docs/progress/P1-04.md). The 2026-10-21 baseline passes 18 frontend tests plus a real browser task lifecycle E2E; production initial bundle is 392.15 kB under the unchanged 500 kB budget. PrimeNG/Aura and the authenticated shell load lazily; unused NgRx initialization is removed. `npm.cmd ci` restored the existing lockfile without application dependency version changes.

## Backend Integration

The frontend calls the API base URL from:

```ts
src/app/core/constants/app.constants.ts
```

Access and refresh tokens are stored in localStorage; the interceptor refreshes qualifying 401 responses and attaches bearer tokens to API requests through `src/app/core/interceptors/auth.interceptor.ts`.

When the backend is unavailable, selected services keep mock data visible so UI review remains possible.

## Run

```powershell
npm install
npm start
```

Open `http://localhost:4200`.

## Build

```powershell
npm run build
```

## Screenshots

Screenshots are stored in the root `docs/screenshots/` folder.

Current screenshot:

- `docs/screenshots/login.png`

Recommended screenshots before publishing the portfolio repository:

- `docs/screenshots/dashboard.png`
- `docs/screenshots/task-board.png`
- `docs/screenshots/task-detail.png`
- `docs/screenshots/projects.png`
- `docs/screenshots/inter-department-requests.png`

P1-05 update (2026-10-21): GET tasks/projects/inter-department-requests now returns {items,total,page,pageSize}, default 25 and max 100, with scoped server filters/search/sort. Frontend URLs restore list state. No new DB migration required. See [P1-05 contract and verification](../docs/progress/P1-05.md).

P1-05 verification: **109 backend/browser tests and 23 frontend tests pass**, with no skipped tests in the full -Browser run. Production initial bundle: **392.36 kB**, no budget warning. Next: P1-06 subtask/parent progress.

P1-06 update (2026-10-21): migration 0006 owns checklist normalization, transactional parent progress/suggestion, due/assignment/frozen-parent integrity and audit/activity. UI uses confirmed snapshots and auto/manual mode. Baseline: 116 backend/browser and 27 frontend tests pass; initial bundle stays under 500 kB. See [P1-06 rules and deployment evidence](../docs/progress/P1-06.md).

Migration 0006 is applied to the existing DB; no pending migration. Counts preserved at 3 tasks/4 subtasks, parent/checklist consistency and rollback-only live trigger probe verified.
