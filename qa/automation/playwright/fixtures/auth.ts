import { Page, APIRequestContext } from '@playwright/test';
import * as path from 'path';
import * as fs from 'fs';

/** Set by scripts/Test-Playwright.ps1 to the throw-away API; the default is a locally started one. */
export const API_BASE = process.env.ETMS_API_BASE || 'https://localhost:7154/api';

/** A date some days from today, as yyyy-MM-dd. Fixed dates turn overdue sooner or later. */
export const dueIn = (days: number): string => new Date(Date.now() + (days * 24 + 7) * 3600_000).toISOString().slice(0, 10);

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

// Tokens of one server mean nothing to another.
const TOKEN_CACHE_FILE = process.env.ETMS_PW_ARTIFACTS
  ? path.join(process.env.ETMS_PW_ARTIFACTS, 'token-cache.json')
  : path.resolve(__dirname, '..', '.token-cache.json');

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
    // The server allows 10 sign-ins a minute; wait for the next minute instead of failing an unrelated case.
    for (let i = 0; i < 13 && res.status() === 429; i++) {
      await new Promise((resolve) => setTimeout(resolve, 5000));
      res = await request.post(`${API_BASE}/auth/login`, { data: { email, password: pwd } });
    }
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
  // Exactly the session the sign-in form stores: extra fields here once hid that real users lacked them.
  await page.addInitScript(([t, r, uStr]) => {
    localStorage.setItem('etms-auth-token', t as string);
    localStorage.setItem('etms-refresh-token', r as string);
    localStorage.setItem('etms-auth-user', uStr as string);
  }, [body.accessToken, body.refreshToken, JSON.stringify(body.user)]);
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
/** Calls the API as one of the QA accounts. */
export async function apiAs(request: APIRequestContext, roleKey: string, method: 'get' | 'post' | 'put' | 'delete', p: string, data?: object) {
  const { accessToken } = await loginViaApi(request, ACCOUNTS[roleKey].email, ACCOUNTS[roleKey].pwd);
  return request[method](`${API_BASE}${p}`, { headers: { Authorization: `Bearer ${accessToken}` }, ...(data ? { data } : {}) });
}
export async function userId(request: APIRequestContext, roleKey: string): Promise<string> {
  return ((await loginViaApi(request, ACCOUNTS[roleKey].email, ACCOUNTS[roleKey].pwd)).user as { id: string }).id;
}
export async function departmentId(request: APIRequestContext, code: string): Promise<number> {
  const all = (await (await apiAs(request, 'admin', 'get', '/departments')).json()) as Array<{ id: number; code?: string }>;
  const found = all.find((d) => (d.code || '').toUpperCase() === code);
  if (!found) throw new Error(`Seed: no department ${code}`);
  return found.id;
}

/** Creates an IT task given to empIt. Throws when refused: a case without its data proves nothing. */
export async function createTask(request: APIRequestContext, title: string, extra: object = {}, by = 'admin'): Promise<string> {
  const res = await apiAs(request, by, 'post', '/tasks', {
    title, departmentId: await departmentId(request, 'IT'), assigneeId: await userId(request, 'empIt'),
    taskType: 'operations', priorityId: 2, dueDate: dueIn(14), ...extra
  });
  if (!res.ok()) throw new Error(`Seed: creating "${title}" answered ${res.status()} ${await res.text()}`);
  return ((await res.json()) as { id: string }).id;
}

/**
 * Fresh seed tasks for the board and detail cases; the ones of earlier cases are archived first.
 *  - PW-TASK-001: IT, given to empIt, watched by watcher, "assigned".
 *  - PW-TASK-CLOSED: walked to "closed" (TD-14).
 *  - PW-TASK-ARCHIVE: archived by TD-12.
 */
export async function ensureSeedTasks(request: APIRequestContext): Promise<{ task001Id: string; closedId: string; archiveId: string }> {
  for (const prefix of ['PW-TASK-001', 'PW-TASK-CLOSED', 'PW-TASK-ARCHIVE']) {
    const old = (await (await apiAs(request, 'admin', 'get', `/tasks?pageSize=100&search=${prefix}`)).json()) as { items: Array<{ id: string }> };
    for (const task of old.items) await apiAs(request, 'admin', 'post', `/tasks/${task.id}/archive`);
  }
  const task001Id = await createTask(request, 'PW-TASK-001 (seed e2e)', { watcherIds: [await userId(request, 'watcher')] });
  const closedId = await createTask(request, 'PW-TASK-CLOSED (seed e2e)');
  for (const statusId of [3, 5, 6]) {
    const res = await apiAs(request, 'admin', 'post', `/tasks/${closedId}/status`, { statusId });
    if (!res.ok()) throw new Error(`Seed: PW-TASK-CLOSED stopped before status ${statusId}: ${res.status()}`);
  }
  return { task001Id, closedId, archiveId: await createTask(request, 'PW-TASK-ARCHIVE (seed e2e)') };
}

/** Sends a request from IT (empIt) to HR and walks it to the wanted status as the HR manager. */
export async function createRequest(request: APIRequestContext, title: string, status: 'new' | 'received' | 'processing' | 'done' = 'new', extra: object = {}): Promise<string> {
  const must = async (res: Promise<import('@playwright/test').APIResponse>) => {
    const done = await res;
    if (!done.ok()) throw new Error(`Seed: request "${title}" answered ${done.status()} ${await done.text()}`);
    return done;
  };
  const created = await must(apiAs(request, 'empIt', 'post', '/inter-department-requests', {
    type: 'recruitment', title, description: 'Phiếu kiểm thử', requesterDepartmentId: await departmentId(request, 'IT'),
    targetDepartmentId: await departmentId(request, 'HR'), priority: 'medium', dueDate: dueIn(7), formValues: {}, note: null, ...extra
  }));
  const { id } = (await created.json()) as { id: string };
  if (status === 'new') return id;
  await must(apiAs(request, 'mgrHr', 'post', `/inter-department-requests/${id}/acknowledge`));
  if (status === 'received') return id;
  await must(apiAs(request, 'mgrHr', 'post', `/inter-department-requests/${id}/assign-owner`, { ownerId: await userId(request, 'empHr') }));
  if (status === 'done') await must(apiAs(request, 'mgrHr', 'post', `/inter-department-requests/${id}/status`, { status: 'done' }));
  return id;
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
        dueDate: dueIn(14)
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
    dueDate: dueIn(14)
  });
  const id = c.ok() ? ((await c.json()) as { id: string }).id : null;
  return { id, title };
}
