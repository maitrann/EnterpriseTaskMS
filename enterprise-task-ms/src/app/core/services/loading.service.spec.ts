import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { LoadingService } from './loading.service';

describe('LoadingService', () => {
  let service: LoadingService;
  beforeEach(() => { vi.useFakeTimers(); service = new LoadingService(); });
  afterEach(() => vi.useRealTimers());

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