import { ChangeDetectionStrategy, Component, OnInit, inject } from '@angular/core';
import { AsyncPipe, DatePipe } from '@angular/common';
import { map } from 'rxjs';
import { EventService, LoggedEvent, formatQuantity } from '../../services/event.service';
import { EventTypeService, describeError } from '../../services/event-type.service';

interface DayGroup {
  day: string; // yyyy-MM-dd, local
  events: LoggedEvent[];
}

/** Every logged event, newest first and grouped by day; an event logged in error can be deleted. */
@Component({
  selector: 'app-history-page',
  imports: [AsyncPipe, DatePipe],
  templateUrl: './history-page.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
})
export class HistoryPageComponent implements OnInit {
  private readonly eventService = inject(EventService);
  private readonly eventTypeService = inject(EventTypeService);

  readonly isLoading$ = this.eventService.isLoading$;
  readonly error$ = this.eventService.error$;
  readonly days$ = this.eventService.events$.pipe(map(groupByDay));
  // Quantity labels, by event type id, to show next to quantities.
  readonly labels$ = this.eventTypeService.eventTypes$.pipe(
    map((types) => new Map(types.map((t) => [t.eventTypeId, t.quantityLabel]))),
  );

  deleteError: string | null = null;
  readonly formatQuantity = formatQuantity;

  ngOnInit(): void {
    this.eventService.load();
  }

  retry(): void {
    this.eventService.load();
  }

  delete(event: LoggedEvent): void {
    if (!confirm(`Delete "${event.description}"?`)) return;
    this.deleteError = null;
    this.eventService.delete(event.eventId).subscribe({
      error: (error) => (this.deleteError = describeError(error, 'delete that event')),
    });
  }
}

function groupByDay(events: LoggedEvent[]): DayGroup[] {
  const groups: DayGroup[] = [];
  for (const event of events) {
    const when = new Date(event.occurredAt);
    const day = `${when.getFullYear()}-${String(when.getMonth() + 1).padStart(2, '0')}-${String(when.getDate()).padStart(2, '0')}`;
    const last = groups[groups.length - 1];
    if (last?.day === day) {
      last.events.push(event);
    } else {
      groups.push({ day, events: [event] });
    }
  }
  return groups;
}
