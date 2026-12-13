import { Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { BehaviorSubject, Observable, map, tap } from 'rxjs';
import { SettingsService } from '../settings/settings.service';

export interface EventType {
  eventTypeId: string;
  name: string;
  hasQuantity: boolean;
  quantityLabel: string | null;
  defaultQuantity: number | null;
  hasText: boolean;
  textLabel: string | null;
  sortOrder: number;
  archived: boolean;
  // The tags offered as chips when logging this type, in display order.
  tags: string[];
}

export interface EventTypeChanges {
  name: string;
  hasQuantity: boolean;
  quantityLabel: string | null;
  defaultQuantity: number | null;
  hasText: boolean;
  textLabel: string | null;
  tags: string[];
}

/**
 * The user's event types, archived ones included. Every change reloads the list, so the Log
 * and Event types pages always show the same thing.
 */
@Injectable({ providedIn: 'root' })
export class EventTypeService {
  private readonly eventTypesSubject = new BehaviorSubject<EventType[]>([]);
  readonly eventTypes$ = this.eventTypesSubject.asObservable();
  readonly activeEventTypes$ = this.eventTypes$.pipe(map((types) => types.filter((t) => !t.archived)));

  private readonly errorSubject = new BehaviorSubject<string | null>(null);
  readonly error$ = this.errorSubject.asObservable();

  private readonly url: string;

  constructor(
    private http: HttpClient,
    settingsService: SettingsService,
  ) {
    this.url = `${settingsService.settings.apiUrl}/api/event-types`;
  }

  load(): void {
    this.http.get<EventType[]>(`${this.url}?includeArchived=true`).subscribe({
      next: (types) => {
        this.eventTypesSubject.next(types);
        this.errorSubject.next(null);
      },
      error: (error) => this.errorSubject.next(describeError(error, 'load event types')),
    });
  }

  create(changes: EventTypeChanges): Observable<EventType> {
    return this.http.post<EventType>(this.url, changes).pipe(tap(() => this.load()));
  }

  /** Saves the type's fields, and its tags if given (otherwise they are left as they are). */
  update(type: EventType, tags?: string[]): Observable<void> {
    const { name, hasQuantity, quantityLabel, defaultQuantity, hasText, textLabel, sortOrder, archived } = type;
    const body = { name, hasQuantity, quantityLabel, defaultQuantity, hasText, textLabel, sortOrder, archived, tags };
    return this.http
      .put<void>(`${this.url}/${type.eventTypeId}`, body)
      .pipe(tap(() => this.load()));
  }

  archive(eventTypeId: string): Observable<void> {
    return this.http.delete<void>(`${this.url}/${eventTypeId}`).pipe(tap(() => this.load()));
  }
}

/** A short message for a failed request, using the API's own text where it gave one. */
export function describeError(error: any, action: string): string {
  if (error?.status === 401) {
    return `Couldn't ${action}: an API key is needed (set it under π).`;
  }
  if (typeof error?.error === 'string' && error.error.length > 0) {
    return error.error;
  }
  return `Couldn't ${action}${error?.status ? ` (${error.status})` : ''}.`;
}
