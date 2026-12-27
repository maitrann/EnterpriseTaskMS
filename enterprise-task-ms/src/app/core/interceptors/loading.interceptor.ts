import { HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { finalize } from 'rxjs';

import { LoadingService } from '../services/loading.service';

/** Every call moves the bar at the top, except the bell, which refreshes itself in the background. */
export const loadingInterceptor: HttpInterceptorFn = (request, next) => {
  if (request.url.includes('/notifications')) return next(request);
  return next(request).pipe(finalize(inject(LoadingService).begin()));
};