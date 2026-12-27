import { CommonModule } from '@angular/common';
import { Component, Input } from '@angular/core';
import { ServerListState } from './server-list-state';

type ListState = Pick<ServerListState<unknown>, 'query' | 'search' | 'change' | 'pageSize' | 'loading' | 'empty' | 'page' | 'pages' | 'total' | 'error' | 'reload'>;

/** Search, sort and dates. Page-specific filters go between the tags. */
@Component({ selector: 'app-server-list-controls', standalone: true, imports: [CommonModule], template: `
  <section class="filter-row surface-card" aria-label="Tìm kiếm và lọc">
    <label class="filter-search">Tìm kiếm<input type="search" maxlength="200" [value]="state.query()['search'] || ''" (input)="state.search($any($event.target).value)" placeholder="Tên, mã hoặc mô tả..." /></label>
    <ng-content />
    <label>Sắp xếp<select [value]="state.query()['sort']" (change)="state.change({sort:$any($event.target).value})"><option value="createdAt">Ngày tạo</option><option value="updatedAt">Ngày cập nhật</option><option value="title">Tên</option><option value="dueDate">Hạn xử lý</option></select></label>
    <label>Thứ tự<select [value]="state.query()['direction']" (change)="state.change({direction:$any($event.target).value})"><option value="desc">Giảm dần</option><option value="asc">Tăng dần</option></select></label>
    <label>Hạn từ<input type="date" [value]="state.query()['dueFrom'] || ''" (change)="state.change({dueFrom:$any($event.target).value || null})" /></label>
    <label>Hạn đến<input type="date" [value]="state.query()['dueTo'] || ''" (change)="state.change({dueTo:$any($event.target).value || null})" /></label>
  </section>
  <p class="list-note loading-note" aria-live="polite" *ngIf="state.loading() && !state.empty()">Đang cập nhật danh sách...</p>
  <p class="ds-load-error" role="alert" *ngIf="state.error()">{{ state.error() }} <button class="ds-action" type="button" (click)="state.reload()">Thử lại</button></p>
  <p class="list-note" *ngIf="!state.loading() && !state.error() && !state.total()">Không có dữ liệu phù hợp.</p>
`, styles: [':host{display:block}.list-note{margin-top:12px;color:var(--etms-text-secondary)}.ds-load-error{margin-top:12px}'] })
export class ServerListControlsComponent { @Input({ required: true }) state!: ListState; }

/** Sits under the list it pages through. */
@Component({ selector: 'app-server-list-pager', standalone: true, template: `
  <nav class="pager" aria-label="Phân trang">
    <label>Số dòng <select [value]="state.pageSize()" (change)="state.change({pageSize:$any($event.target).value})"><option value="10">10</option><option value="25">25</option><option value="50">50</option><option value="100">100</option></select></label>
    <span>{{ state.empty() ? 'Đang tải...' : 'Trang ' + state.page() + ' / ' + (state.pages() || 1) + ' · ' + state.total() + ' kết quả' }}</span>
    <button type="button" [disabled]="state.loading() || state.page() <= 1" (click)="state.change({page:state.page()-1})">Trang trước</button>
    <button type="button" [disabled]="state.loading() || state.page() >= state.pages()" (click)="state.change({page:state.page()+1})">Trang sau</button>
  </nav>
` })
export class ServerListPagerComponent { @Input({ required: true }) state!: ListState; }
