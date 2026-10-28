import { CommonModule } from '@angular/common';
import { Component, Input } from '@angular/core';
import { ServerListState } from './server-list-state';

@Component({ selector: 'app-server-list-controls', standalone: true, imports: [CommonModule], template: `
  <section class="controls surface-card" aria-label="Tìm kiếm và phân trang">
    <label>Tìm kiếm<input type="search" maxlength="200" [value]="state.query()['search'] || ''" (input)="state.search($any($event.target).value)" placeholder="Tên, mã hoặc mô tả..." /></label>
    <label>Sắp xếp<select [value]="state.query()['sort']" (change)="state.change({sort:$any($event.target).value})"><option value="createdAt">Ngày tạo</option><option value="updatedAt">Ngày cập nhật</option><option value="title">Tên</option><option value="dueDate">Hạn xử lý</option></select></label>
    <label>Thứ tự<select [value]="state.query()['direction']" (change)="state.change({direction:$any($event.target).value})"><option value="desc">Giảm dần</option><option value="asc">Tăng dần</option></select></label>
    <label>Hạn từ<input type="date" [value]="state.query()['dueFrom'] || ''" (change)="state.change({dueFrom:$any($event.target).value || null})" /></label>
    <label>Hạn đến<input type="date" [value]="state.query()['dueTo'] || ''" (change)="state.change({dueTo:$any($event.target).value || null})" /></label>
    <label>Số dòng<select [value]="state.pageSize()" (change)="state.change({pageSize:$any($event.target).value})"><option value="10">10</option><option value="25">25</option><option value="50">50</option><option value="100">100</option></select></label>
    <button type="button" [disabled]="state.loading() || state.page() <= 1" (click)="state.change({page:state.page()-1})">Trang trước</button>
    <span>Trang {{ state.page() }} / {{ state.pages() || 1 }} · {{ state.total() }} kết quả</span>
    <button type="button" [disabled]="state.loading() || state.page() >= state.pages()" (click)="state.change({page:state.page()+1})">Trang sau</button>
    <p aria-live="polite" *ngIf="state.loading()">Đang tải...</p>
    <p role="alert" *ngIf="state.error()">{{ state.error() }} <button type="button" (click)="state.reload()">Thử lại</button></p>
    <p *ngIf="!state.loading() && !state.error() && !state.total()">Không có dữ liệu phù hợp.</p>
    <small>Các chỉ số bên dưới chỉ tính dữ liệu trong trang đang xem.</small>
  </section>
  `, styles: [`.controls{display:flex;flex-wrap:wrap;align-items:center;gap:12px;padding:20px;margin-bottom:20px}label{display:flex;flex-direction:column;gap:6px}input,select,button{padding:8px;border:1px solid #cbd5e1;border-radius:8px;background:white;color:#0f172a}button:disabled{opacity:.45}small{flex-basis:100%;color:#64748b}`] })
export class ServerListControlsComponent { @Input({ required: true }) state!: Pick<ServerListState<unknown>, 'query' | 'search' | 'change' | 'pageSize' | 'loading' | 'page' | 'pages' | 'total' | 'error' | 'reload'>; }
