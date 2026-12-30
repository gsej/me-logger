import { Injectable } from '@angular/core';
import { ActAsService } from './act-as.service';

/**
 * Single owner of the API key stored in localStorage, an alternative to signing in (AuthService).
 * While there is one, it is used instead of the session.
 */
@Injectable({ providedIn: 'root' })
export class ApiKeyService {
  private readonly storageKey = 'api_key';

  get(): string | null {
    return localStorage.getItem(this.storageKey);
  }

  /** An empty value removes the key. Also forgets who we were acting as, which belonged to the previous key's user. */
  set(value: string): void {
    if (value) {
      localStorage.setItem(this.storageKey, value);
    } else {
      localStorage.removeItem(this.storageKey);
    }
    localStorage.removeItem(ActAsService.storageKey);
  }
}
