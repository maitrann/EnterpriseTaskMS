import { HttpContextToken, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { finalize } from 'rxjs';

import { LoadingService } from '../services/loading.service';

/** Set on calls nobody asked for, such as a board refreshing itself: they must not look like waiting. */
export const BACKGROUND_REQUEST = new HttpContextToken(() => false);

/** Every call moves the bar at the top, except the bell, which refreshes itself in the background. */
export const loadingInterceptor: HttpInterceptorFn = (request, next) => {
  if (request.context.get(BACKGROUND_REQUEST) || request.url.includes('/notifications')) return next(request);
  return next(request).pipe(finalize(inject(LoadingService).begin()));
};