import { Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { BehaviorSubject, Observable, tap } from 'rxjs';
import { SettingsService } from '../settings/settings.service';
import { describeError } from './event-type.service';

export interface LoggedEvent {
  eventId: string;
  occurredAt: string;
  eventTypeId: string | null;
  description: string;
  quantity: number | null;
  text: string | null;
  notes: string | null;
  tags: string[];
}

/**
 * A new event: of a type (eventTypeId, plus quantity if it has one, optionally text if it has a
 * text input, and any of its tags), or free text (description).
 */
export interface NewEvent {
  eventTypeId?: string;
  description?: string;
  quantity?: number;
  text?: string;
  tags?: string[];
  notes?: string;
  // Omitted to mean "now", as the server sees it.
  occurredAt?: string;
}

/**
 * A quantity for display: whole numbers as integers (2), others with up to 2 decimal places and
 * no trailing zeros (2.5, 0.25).
 */
export function formatQuantity(quantity: number): string {
  return Number(quantity.toFixed(2)).toString();
}

/** The user's logged events, newest first. Logging or deleting one reloads the list. */
@Injectable({ providedIn: 'root' })
export class EventService {
  private readonly eventsSubject = new BehaviorSubject<LoggedEvent[]>([]);
  readonly events$ = this.eventsSubject.asObservable();

  private readonly isLoadingSubject = new BehaviorSubject<boolean>(false);
  readonly isLoading$ = this.isLoadingSubject.asObservable();

  private readonly errorSubject = new BehaviorSubject<string | null>(null);
  readonly error$ = this.errorSubject.asObservable();

  private readonly url: string;

  constructor(
    private http: HttpClient,
    settingsService: SettingsService,
  ) {
    this.url = `${settingsService.settings.apiUrl}/api/events`;
  }

  load(): void {
    this.isLoadingSubject.next(true);
    this.http.get<LoggedEvent[]>(this.url).subscribe({
      next: (events) => {
        this.eventsSubject.next(events);
        this.errorSubject.next(null);
        this.isLoadingSubject.next(false);
      },
      error: (error) => {
        this.errorSubject.next(describeError(error, 'load events'));
        this.isLoadingSubject.next(false);
      },
    });
  }

  log(event: NewEvent): Observable<LoggedEvent> {
    return this.http.post<LoggedEvent>(this.url, event).pipe(tap(() => this.load()));
  }

  delete(eventId: string): Observable<void> {
    return this.http.delete<void>(`${this.url}/${eventId}`).pipe(tap(() => this.load()));
  }
}
