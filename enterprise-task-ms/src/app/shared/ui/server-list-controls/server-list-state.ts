import { DestroyRef, computed, inject, signal } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { ActivatedRoute, Router } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { firstValueFrom } from 'rxjs';
import { API_BASE_URL } from '../../../core/constants/app.constants';
import { ListPage } from '../../../core/models/list-page.model';

export class ServerListState<T> {
  private readonly http = inject(HttpClient);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly destroy = inject(DestroyRef);
  readonly items = signal<T[]>([]);
  readonly total = signal(0);
  readonly loading = signal(false);
  readonly error = signal('');
  readonly query = signal<Record<string, string>>({});
  /** Waiting with nothing to show yet; a refresh of the same page keeps its rows on screen. */
  readonly empty = computed(() => this.loading() && !this.items().length);
  private loadedQuery = '';
  private ticket = 0;
  private timer?: ReturnType<typeof setTimeout>;
  private disposed = false;
  constructor(private readonly path: string, private readonly map: (items: T[]) => T[] = items => items, private readonly onLoaded?: (items: T[]) => void) {
    this.destroy.onDestroy(() => { this.disposed = true; ++this.ticket; clearTimeout(this.timer); });
    this.route.queryParamMap.pipe(takeUntilDestroyed()).subscribe(params => {
      const query: Record<string,string> = {};
      for (const key of ['page','pageSize','search','sort','direction','status','type','departmentId','ownerId','priority','dueFrom','dueTo']) {
        if (params.get(key)) query[key] = params.get(key)!;
      }
      query['page'] = this.positive(query['page'], 1).toString();
      query['pageSize'] = this.positive(query['pageSize'], 25, 100).toString();
      query['sort'] ||= 'createdAt'; query['direction'] ||= 'desc';
      this.query.set(query); void this.reload();
    });
  }
  private positive(value: string | undefined, fallback: number, max = 2147483647) { const n = Number(value); return Number.isInteger(n) && n > 0 && n <= max ? n : fallback; }
  page() { return Number(this.query()['page'] ?? 1); }
  pageSize() { return Number(this.query()['pageSize'] ?? 25); }
  pages() { return Math.ceil(this.total() / this.pageSize()); }
  change(changes: Record<string, string | number | null>) {
    clearTimeout(this.timer);
    void this.router.navigate([], { relativeTo: this.route, queryParams: { page: 1, ...changes }, queryParamsHandling: 'merge' });
  }
  search(value: string) { clearTimeout(this.timer); this.timer = setTimeout(() => this.change({ search: value.trim() || null }), 300); }
  async reload() {
    const ticket = ++this.ticket; this.loading.set(true); this.error.set('');
    const key = JSON.stringify(this.query()); if (key !== this.loadedQuery) this.items.set([]);
    this.loadedQuery = key;
    try {
      const result = await firstValueFrom(this.http.get<ListPage<T>>(`${API_BASE_URL}/${this.path}`, { params: new HttpParams({ fromObject: this.query() }) }));
      if (ticket !== this.ticket || this.disposed) return;
      if (result.total > 0 && this.page() > Math.ceil(result.total / this.pageSize())) { this.change({ page: Math.ceil(result.total / this.pageSize()) }); return; }
      this.total.set(result.total); const items = this.map(result.items); this.items.set(items); this.onLoaded?.(items);
    } catch { if (ticket === this.ticket && !this.disposed) { this.items.set([]); this.total.set(0); this.error.set('Không thể tải danh sách. Vui lòng thử lại.'); } }
    finally { if (ticket === this.ticket && !this.disposed) this.loading.set(false); }
  }
}
