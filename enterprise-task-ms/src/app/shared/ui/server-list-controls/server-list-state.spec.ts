import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ActivatedRoute, Router, convertToParamMap } from '@angular/router';
import { BehaviorSubject } from 'rxjs';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { API_BASE_URL } from '../../../core/constants/app.constants';
import { ServerListState } from './server-list-state';

describe('ServerListState', () => {
  let state: ServerListState<{id:string}>;
  let http: HttpTestingController;
  let params: BehaviorSubject<ReturnType<typeof convertToParamMap>>;
  const navigate = vi.fn();
  beforeEach(() => {
    vi.clearAllMocks();
    params = new BehaviorSubject(convertToParamMap({page: '2',pageSize:'10',search:'Có dấu',status:'active'}));
    TestBed.configureTestingModule({providers:[provideHttpClient(),provideHttpClientTesting(),
      {provide:ActivatedRoute,useValue:{queryParamMap:params}}, {provide:Router,useValue:{navigate}}]});
    http = TestBed.inject(HttpTestingController);
    state = TestBed.runInInjectionContext(() => new ServerListState<{id:string}>('projects'));
  });
  afterEach(() => http.verify());

  it('restores query values and counts from the server and resets page on filter changes', async () => {
    const request = http.expectOne(r=>r.url===`${API_BASE_URL}/projects`);
    expect(request.request.params.get('page')).toBe('2');
    expect(request.request.params.get('search')).toBe('Có dấu');
    expect(request.request.params.get('status')).toBe('active');
    request.flush({items:[{id:'x'}],total:41,page:2,pageSize:10}); await Promise.resolve();
    expect(state.total()).toBe(41); expect(state.pages()).toBe(5); expect(state.items()).toEqual([{id:'x'}]);
    state.change({search:'Tìm mới'});
    expect(navigate).toHaveBeenCalledWith([],expect.objectContaining({queryParams:{page:1,search:'Tìm mới'},queryParamsHandling:'merge'}));
  });

  it('does not replace the current error with a stale response', async () => {
    const first = http.expectOne(r=>r.url===`${API_BASE_URL}/projects`);
    params.next(convertToParamMap({search:'mới'}));
    http.expectOne(r=>r.url===`${API_BASE_URL}/projects`).flush(null,{status:503,statusText:'Unavailable'});
    await Promise.resolve();
    first.flush({items:[{id:'stale'}],total:99,page:2,pageSize:10}); await Promise.resolve();
    expect(state.items()).toEqual([]); expect(state.total()).toBe(0); expect(state.error()).toContain('Không thể tải');
    expect(state.loading()).toBe(false);
  });
});
