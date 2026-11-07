import { Page, APIRequestContext } from '@playwright/test';
import * as path from 'path';
import * as fs from 'fs';

export const API_BASE = 'https://localhost:7154/api';

/** Synthetic account identities; real passwords live in ignored local configuration or env. */
type QaAccount = { email: string; pwd: string; role: string };
const qaRoot = path.resolve(__dirname, '..', '..', '..');
const exampleAccounts = JSON.parse(fs.readFileSync(path.join(qaRoot, 'accounts.example.json'), 'utf-8')) as Record<string, QaAccount>;
const localPath = process.env.ETMS_QA_ACCOUNTS_FILE || path.join(qaRoot, 'accounts.local.json');
function readLocalAccounts(): Record<string, Partial<QaAccount>> {
  if (!fs.existsSync(localPath)) return {};
  try { return JSON.parse(fs.readFileSync(localPath, 'utf-8')); }
  catch { throw new Error('Cannot read local QA account configuration.'); }
}
const localAccounts = readLocalAccounts();
export const ACCOUNTS: Record<string, QaAccount> = Object.fromEntries(
  Object.entries(exampleAccounts).map(([key, defaults]) => [key, {
    ...defaults, ...localAccounts[key],
    email: process.env[`ETMS_QA_${key.toUpperCase()}_EMAIL`] || localAccounts[key]?.email || defaults.email,
    pwd: process.env[`ETMS_QA_${key.toUpperCase()}_PASSWORD`] || localAccounts[key]?.pwd || ''
  }])
);

type LoginResponse = { accessToken: string; refreshToken: string; user: unknown };

const TOKEN_CACHE_FILE = path.resolve(__dirname, '..', '.token-cache.json');

function loadDiskCache(): Record<string, LoginResponse> {
  try {
    if (fs.existsSync(TOKEN_CACHE_FILE)) {
      return JSON.parse(fs.readFileSync(TOKEN_CACHE_FILE, 'utf-8'));
    }
  } catch {}
  return {};
}

function saveDiskCache(cache: Record<string, LoginResponse>) {
  try {
    fs.writeFileSync(TOKEN_CACHE_FILE, JSON.stringify(cache, null, 2), 'utf-8');
  } catch {}
}

function isTokenValid(token?: string): boolean {
  if (!token) return false;
  try {
    const parts = token.split('.');
    if (parts.length !== 3) return false;
    const payload = JSON.parse(Buffer.from(parts[1], 'base64').toString('utf-8'));
    if (payload.exp && Date.now() / 1000 > payload.exp - 60) {
      return false;
    }
    return true;
  } catch {
    return false;
  }
}

const diskCache = loadDiskCache();
const tokenCache = new Map<string, Promise<LoginResponse>>();

/** Lay token qua API (dung cho auth nhanh, khong qua form UI). */
export async function loginViaApi(request: APIRequestContext, email: string, pwd: string, forceRefresh = false): Promise<LoginResponse> {
  if (!email || !pwd) throw new Error('Configure qa/accounts.local.json or ETMS_QA_<KEY>_PASSWORD before hosted tests.');
  const cacheKey = `${email}:${pwd}`;
  if (!forceRefresh && diskCache[cacheKey] && isTokenValid(diskCache[cacheKey].accessToken)) {
    return diskCache[cacheKey];
  }
  tokenCache.delete(cacheKey);
  const p = (async () => {
    let res = await request.post(`${API_BASE}/auth/login`, { data: { email, password: pwd } });
    if (!res.ok() && res.status() >= 500) {
      await new Promise((resolve) => setTimeout(resolve, 1000));
      res = await request.post(`${API_BASE}/auth/login`, { data: { email, password: pwd } });
    }
    if (!res.ok()) {
      tokenCache.delete(cacheKey);
      throw new Error(`Login API that bai cho ${email}: ${res.status()}`);
    }
    const data = (await res.json()) as LoginResponse;
    diskCache[cacheKey] = data;
    saveDiskCache(diskCache);
    return data;
  })();
  tokenCache.set(cacheKey, p);
  return p;
}

/**
 * Dang nhap nhanh theo role: goi API roi set localStorage truoc khi app load.
 * Dung cho MOI man hinh tru cac ca trong TC-UI-LOGIN (phai thao tac form that).
 * Goi TRUOC page.goto(...).
 */
export async function loginAs(page: Page, roleKey: keyof typeof ACCOUNTS): Promise<void> {
  const acc = ACCOUNTS[roleKey];
  const body = await loginViaApi(page.request, acc.email, acc.pwd);
  const u = body.user as { departmentId?: number; role?: string };
  const user = {
    ...body.user,
    canCreateRequest: true,
    departmentCode: String(u?.departmentId ?? ''),
    departmentName: acc.email.includes('.hr') ? 'Human Resources' : 'Information Technology',
    requestAccessRole: acc.role === 'manager' || acc.role === 'admin' ? 'coordinator' : 'requester'
  };
  await page.addInitScript(([t, r, uStr]) => {
    localStorage.setItem('etms-auth-token', t as string);
    localStorage.setItem('etms-refresh-token', r as string);
    localStorage.setItem('etms-auth-user', uStr as string);
  }, [body.accessToken, body.refreshToken, JSON.stringify(user)]);
}

/** Thu muc evidence theo ngay: qa/evidence/runs/<yyyy-MM-dd>-ui-pw/ */
export function evidenceDir(): string {
  const d = new Date().toISOString().slice(0, 10);
  const dir = path.resolve(__dirname, '..', '..', 'evidence', 'runs', `${d}-ui-pw`);
  fs.mkdirSync(dir, { recursive: true });
  return dir;
}

/** Chup anh evidence dat ten theo ID ca (vd TC-UI-TB-08). */
export async function shot(page: Page, caseId: string): Promise<void> {
  await page.screenshot({ path: path.join(evidenceDir(), `${caseId}.png`), fullPage: true });
}

// ===================== Seed data cho cac ca tuong tac / destructive =====================
// request (page.request hoac fixture 'request') ke thua ignoreHTTPSErrors:true tu config.

async function authedGet(request: APIRequestContext, token: string, p: string) {
  return request.get(`${API_BASE}${p}`, { headers: { Authorization: `Bearer ${token}` } });
}
async function authedPost(request: APIRequestContext, token: string, p: string, body: unknown) {
  return request.post(`${API_BASE}${p}`, { headers: { Authorization: `Bearer ${token}` }, data: body as object });
}
async function authedPut(request: APIRequestContext, token: string, p: string, body: unknown) {
  return request.put(`${API_BASE}${p}`, { headers: { Authorization: `Bearer ${token}` }, data: body as object });
}

/**
 * Tao (idempotent) 2 task seed cho cac ca tuong tac:
 *  - PW-TASK-001  : phong IT, gan cho empIt (de employee.IT nhin thay), status 2 (Da phan cong) -> TB-08, TD-04/05/08/09/10/11/13.
 *  - PW-TASK-CLOSED: di het workflow den 'Da dong' (status 6) -> TD-14.
 * Goi trong test.beforeAll(async ({ request }) => { await ensureSeedTasks(request); }).
 * Tra ve id (hoac null neu that bai, de test fail ro rang thay vi skip im lang).
 */
export async function ensureSeedTasks(
  request: APIRequestContext
): Promise<{ task001Id: string | null; closedId: string | null; archiveId: string | null }> {
  const admin = await loginViaApi(request, ACCOUNTS.admin.email, ACCOUNTS.admin.pwd);
  const empIt = await loginViaApi(request, ACCOUNTS.empIt.email, ACCOUNTS.empIt.pwd);
  const empItId = (empIt.user as { id?: string }).id ?? null;
  const watcher = await loginViaApi(request, ACCOUNTS.watcher.email, ACCOUNTS.watcher.pwd);
  const watcherId = (watcher.user as { id?: string }).id ?? null;

  const depRes = await authedGet(request, admin.accessToken, '/departments');
  const deps = depRes.ok() ? ((await depRes.json()) as Array<{ id: number; code?: string }>) : [];
  const itDeptId = deps.find((d) => (d.code || '').toUpperCase() === 'IT')?.id ?? 1;

  const findByPrefix = async (prefix: string): Promise<{ id: string; statusId: number; revision: number; title: string } | null> => {
    const r = await authedGet(request, admin.accessToken, `/tasks?page=1&pageSize=10&search=${encodeURIComponent(prefix)}`);
    if (!r.ok()) return null;
    const j = (await r.json()) as { items?: Array<{ id: string; title: string; statusId: number; revision: number }> };
    const found = j.items?.find((t) => (t.title || '').startsWith(prefix));
    return found ? { id: found.id, statusId: found.statusId, revision: found.revision, title: found.title } : null;
  };

  // PW-TASK-001 (IT, assigned to empIt, watched by watcher, status 2 - Assigned)
  let t001 = await findByPrefix('PW-TASK-001');
  let task001Id: string | null = null;
  if (!t001 || t001.statusId !== 2 || t001.title !== 'PW-TASK-001 (seed e2e)') {
    if (t001) {
      await authedPut(request, admin.accessToken, `/tasks/${t001.id}`, {
        title: `PW-OLD-${Date.now().toString().slice(-4)}`,
        departmentId: itDeptId,
        statusId: t001.statusId,
        expectedRevision: t001.revision,
        progress: 0
      });
    }
    const c = await authedPost(request, admin.accessToken, '/tasks', {
      title: 'PW-TASK-001 (seed e2e)',
      departmentId: itDeptId,
      projectId: 'ff509987-d181-4027-81a2-cbf279bde178',
      assigneeId: empItId,
      watcherIds: watcherId ? [watcherId] : [],
      taskType: 'feature',
      priorityId: 2,
      dueDate: '2026-12-31'
    });
    task001Id = c.ok() ? ((await c.json()) as { id: string }).id : null;
    if (task001Id) {
      const s = await authedPost(request, admin.accessToken, `/tasks/${task001Id}/status`, { statusId: 2 });
      if (!s.ok()) console.warn(`[seed] PW-TASK-001 status 2 error: ${s.status()}`);
    }
  } else {
    task001Id = t001.id;
    // Ensure watcher is assigned
    if (watcherId) {
      await authedPut(request, admin.accessToken, `/tasks/${task001Id}`, {
        title: t001.title,
        departmentId: itDeptId,
        projectId: 'ff509987-d181-4027-81a2-cbf279bde178',
        statusId: 2,
        expectedRevision: t001.revision,
        assigneeId: empItId,
        taskType: 'feature',
        priorityId: 2,
        dueDate: '2026-12-31',
        watcherIds: [watcherId],
        progress: 0
      });
    }
  }

  // PW-TASK-CLOSED (walk status: new->assigned->in_progress->completed->closed = 2,3,5,6)
  let tClosed = await findByPrefix('PW-TASK-CLOSED');
  let closedId: string | null = null;
  if (!tClosed || tClosed.statusId !== 6) {
    const c = await authedPost(request, admin.accessToken, '/tasks', {
      title: 'PW-TASK-CLOSED (seed e2e)',
      departmentId: itDeptId,
      assigneeId: empItId,
      taskType: 'feature',
      priorityId: 2,
      dueDate: '2026-12-31'
    });
    closedId = c.ok() ? ((await c.json()) as { id: string }).id : null;
    if (closedId) {
      for (const statusId of [2, 3, 5, 6]) {
        const r = await authedPost(request, admin.accessToken, `/tasks/${closedId}/status`, { statusId });
        if (!r.ok()) { console.warn(`[seed] PW-TASK-CLOSED dung o status ${statusId}: ${r.status()}`); break; }
      }
    }
  } else {
    closedId = tClosed.id;
  }

  // PW-TASK-ARCHIVE (IT, de ACTIVE - TD-12 se tu archive). Neu run truoc da archive, list khong thay -> tao moi.
  let archiveId: string | null = null;
  const tArch = await findByPrefix('PW-TASK-ARCHIVE');
  if (tArch) {
    archiveId = tArch.id;
  } else {
    const c = await authedPost(request, admin.accessToken, '/tasks', {
      title: 'PW-TASK-ARCHIVE (seed e2e)',
      departmentId: itDeptId,
      assigneeId: empItId,
      taskType: 'feature',
      priorityId: 2,
      dueDate: '2026-12-31'
    });
    archiveId = c.ok() ? ((await c.json()) as { id: string }).id : null;
  }

  return { task001Id, closedId, archiveId };
}

/**
 * Seed phong ban cho ADM-12 (rang buoc vo hieu hoa):
 *  - QABUSY: phong co 1 task active -> deactivate PHAI bi tu choi (notice error). Luon active vi deactivate luon fail.
 * Goi trong test.beforeAll. Tra ve id phong.
 */
export async function ensureSeedDepartments(
  request: APIRequestContext
): Promise<{ busyDeptId: number | null }> {
  const admin = await loginViaApi(request, ACCOUNTS.admin.email, ACCOUNTS.admin.pwd);
  const depRes = await authedGet(request, admin.accessToken, '/departments');
  const deps = depRes.ok()
    ? ((await depRes.json()) as Array<{ id: number; code?: string; companyId: number; isActive: boolean }>)
    : [];
  const companyId = deps[0]?.companyId ?? 1;

  let busyDeptId = deps.find((d) => (d.code || '').toUpperCase() === 'QABUSY')?.id ?? null;
  if (!busyDeptId) {
    const c = await authedPost(request, admin.accessToken, '/departments', {
      companyId,
      code: 'QABUSY',
      name: 'QA Busy Dept (e2e)'
    });
    busyDeptId = c.ok() ? ((await c.json()) as { id: number }).id : null;
  }
  // Dam bao co >=1 task active trong QABUSY de deactivate bi chan
  if (busyDeptId) {
    const r = await authedGet(request, admin.accessToken, `/tasks?page=1&pageSize=5&departmentId=${busyDeptId}`);
    const items = r.ok() ? ((await r.json()) as { items?: unknown[] }).items ?? [] : [];
    if (items.length === 0) {
      await authedPost(request, admin.accessToken, '/tasks', {
        title: 'PW-TASK-BUSY (seed e2e)',
        departmentId: busyDeptId,
        priorityId: 2,
        dueDate: '2026-12-31'
      });
    }
  }
  return { busyDeptId };
}

/**
 * Tao 1 phong ban nhap MOI (unique code moi lan) KHONG task -> de ADM-12 test deactivate THANH CONG.
 * Goi trong test voi page.request, roi reload /admin/departments de thay phong moi.
 */
export async function seedDeactivatableDept(
  request: APIRequestContext
): Promise<{ id: number | null; name: string; code: string }> {
  const admin = await loginViaApi(request, ACCOUNTS.admin.email, ACCOUNTS.admin.pwd);
  const depRes = await authedGet(request, admin.accessToken, '/departments');
  const deps = depRes.ok() ? ((await depRes.json()) as Array<{ companyId: number }>) : [];
  const companyId = deps[0]?.companyId ?? 1;
  const code = `QADX${Date.now().toString().slice(-6)}`;
  const name = `QA Deact ${code}`;
  const c = await authedPost(request, admin.accessToken, '/departments', { companyId, code, name });
  const id = c.ok() ? ((await c.json()) as { id: number }).id : null;
  return { id, name, code };
}

/**
 * Tao 1 task IT MOI, UNIQUE, KHONG co subtask -> dung cho P1-06 (TD-10/11) de phep tinh
 * tien do cha la TAT DINH. Reuse PW-TASK-001 se tich luy subtask qua cac lan chay -> sai so.
 * Tra ve { id, title }. mgrIt (manager scope IT) nhin thay task nay.
 */
export async function seedFreshSubtaskTask(
  request: APIRequestContext
): Promise<{ id: string | null; title: string }> {
  const admin = await loginViaApi(request, ACCOUNTS.admin.email, ACCOUNTS.admin.pwd);
  const empIt = await loginViaApi(request, ACCOUNTS.empIt.email, ACCOUNTS.empIt.pwd);
  const empItId = (empIt.user as { id?: string }).id ?? null;
  const depRes = await authedGet(request, admin.accessToken, '/departments');
  const deps = depRes.ok() ? ((await depRes.json()) as Array<{ id: number; code?: string }>) : [];
  const itDeptId = deps.find((d) => (d.code || '').toUpperCase() === 'IT')?.id ?? 1;
  const title = `PW-TASK-P106-${Date.now().toString().slice(-6)}`;
  const c = await authedPost(request, admin.accessToken, '/tasks', {
    title,
    departmentId: itDeptId,
    assigneeId: empItId,
    taskType: 'feature',
    priorityId: 2,
    dueDate: '2026-12-31'
  });
  const id = c.ok() ? ((await c.json()) as { id: string }).id : null;
  return { id, title };
}
