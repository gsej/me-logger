import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { tap } from 'rxjs/operators';
import { ApiKeyService } from './api-key.service';
import { ActAsService } from './act-as.service';
import { AuthService } from './auth.service';
import { SettingsService } from '../settings/settings.service';

/**
 * Attaches the x-api-key header, if a key is stored, to requests aimed at the API, plus
 * X-Act-As while acting as a managed user. Without a key the browser's session cookie identifies
 * us. A 401 means neither did, which AuthService passes on to show the sign-in screen. Only
 * requests under the configured API base URL's /api/ path are affected.
 */
export const apiKeyInterceptor: HttpInterceptorFn = (req, next) => {
  const apiUrl = inject(SettingsService).settings.apiUrl;
  const apiKeyService = inject(ApiKeyService);
  const authService = inject(AuthService);
  const actAs = inject(ActAsService).get();

  // Requests to the API are `${apiUrl}/api/...`: absolute when the API is on another
  // origin, relative ('/api/...') when it shares the frontend's origin (apiUrl '').
  if (req.url.startsWith(`${apiUrl}/api/`)) {
    const headers: Record<string, string> = {};
    const apiKey = apiKeyService.get();
    if (apiKey) {
      headers['x-api-key'] = apiKey;
    }
    if (actAs) {
      headers['x-act-as'] = actAs;
    }
    return next(req.clone({ setHeaders: headers })).pipe(
      tap({
        error: (error: HttpErrorResponse) => {
          if (error.status === 401) {
            authService.markSignedOut();
          }
        },
      }),
    );
  }

  return next(req);
};
