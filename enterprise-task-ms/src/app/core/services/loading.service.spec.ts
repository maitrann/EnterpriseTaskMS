import { TestBed } from '@angular/core/testing';
import { effect } from '@angular/core';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { LoadingService } from './loading.service';

describe('LoadingService', () => {
  let service: LoadingService;
  beforeEach(() => { vi.useFakeTimers(); service = new LoadingService(); });
  afterEach(() => vi.useRealTimers());

  it('does not make an effect that starts a call run again when the bar appears or hides', () => {
    let runs = 0;
    const ends: Array<() => void> = [];
    TestBed.runInInjectionContext(() => effect(() => { runs++; ends.push(service.begin()); }));
    TestBed.tick();
    vi.advanceTimersByTime(300); TestBed.tick();
    expect(service.visible()).toBe(true);
    ends.forEach((end) => end()); vi.advanceTimersByTime(150); TestBed.tick();
    expect(service.visible()).toBe(false);
    expect(runs).toBe(1);
  });

  it('stays hidden for a quick call', () => {
    const end = service.begin();
    vi.advanceTimersByTime(200); end(); vi.advanceTimersByTime(1000);
    expect(service.visible()).toBe(false);
  });

  it('shows a slow wait until the last call has ended, without blinking between two calls', () => {
    const first = service.begin(); const second = service.begin();
    vi.advanceTimersByTime(300);
    expect(service.visible()).toBe(true);
    first(); first(); vi.advanceTimersByTime(1000);
    expect(service.visible()).toBe(true);
    second(); vi.advanceTimersByTime(100);
    const third = service.begin(); vi.advanceTimersByTime(1000);
    expect(service.visible()).toBe(true);
    third(); vi.advanceTimersByTime(150);
    expect(service.visible()).toBe(false);
  });
});