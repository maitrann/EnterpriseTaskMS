import { createEnvironmentInjector, EnvironmentInjector } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { PrimeNG } from 'primeng/config';

import { shellRoutes } from './shell.routes';

describe('shellRoutes', () => {
  it('applies the PrimeNG theme when the lazy shell loads', () => {
    TestBed.configureTestingModule({});
    const primeng = TestBed.inject(PrimeNG);
    expect(primeng.theme()?.preset).toBeUndefined();
    createEnvironmentInjector(shellRoutes[0].providers!, TestBed.inject(EnvironmentInjector));
    expect(primeng.theme()?.preset).toBeDefined();
  });
});