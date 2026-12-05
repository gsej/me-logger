import { ChangeDetectionStrategy, Component, OnDestroy, OnInit, inject } from '@angular/core';
import { AsyncPipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { EventType, EventTypeService, describeError } from '../../services/event-type.service';
import { EventService, NewEvent } from '../../services/event.service';

/** What has been typed for one row (an event type, or the free-text row) but not yet logged. */
interface RowDraft {
  quantity: number | null;
  text: string;
  notes: string;
  showNotes: boolean;
  saving: boolean;
}

const FREE_TEXT_ROW = 'free-text';

/**
 * The first page: one row per event type to log with a tap, plus a free-text row. A type's
 * quantity starts at its default (empty if it has none, so it must be filled in), and its
 * text input, if it has one, is optional. After logging, the row goes back to that. The time
 * defaults to now; once edited it is used for everything logged until "Now" is pressed or an
 * event is logged, which puts it back to now.
 */
@Component({
  selector: 'app-log-page',
  imports: [AsyncPipe, FormsModule],
  templateUrl: './log-page.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
})
export class LogPageComponent implements OnInit, OnDestroy {
  private readonly eventTypeService = inject(EventTypeService);
  private readonly eventService = inject(EventService);

  readonly eventTypes$ = this.eventTypeService.activeEventTypes$;
  readonly error$ = this.eventTypeService.error$;
  readonly freeTextRow = FREE_TEXT_ROW;

  // The "When" fields, as the inputs give them (local time).
  date = '';
  time = '';
  timeEdited = false;

  freeText = '';
  status: { text: string; ok: boolean } | null = null;

  private drafts = new Map<string, RowDraft>();
  private clockTimer?: ReturnType<typeof setInterval>;
  private statusTimer?: ReturnType<typeof setTimeout>;

  ngOnInit(): void {
    this.eventTypeService.load();
    this.resetToNow();
    // Keep "now" current while the app stays open, unless the user has chosen a time.
    this.clockTimer = setInterval(() => {
      if (!this.timeEdited) this.resetToNow();
    }, 15_000);
  }

  ngOnDestroy(): void {
    clearInterval(this.clockTimer);
    clearTimeout(this.statusTimer);
  }

  draft(id: string, type?: EventType): RowDraft {
    let draft = this.drafts.get(id);
    if (!draft) {
      draft = { quantity: type?.defaultQuantity ?? null, text: '', notes: '', showNotes: false, saving: false };
      this.drafts.set(id, draft);
    }
    return draft;
  }

  onTimeEdited(): void {
    this.timeEdited = true;
  }

  resetToNow(): void {
    const now = new Date();
    this.date = `${now.getFullYear()}-${pad(now.getMonth() + 1)}-${pad(now.getDate())}`;
    this.time = `${pad(now.getHours())}:${pad(now.getMinutes())}`;
    this.timeEdited = false;
  }

  canLog(type: EventType): boolean {
    const draft = this.draft(type.eventTypeId, type);
    return !draft.saving && (!type.hasQuantity || isWholeNumberFromOne(draft.quantity));
  }

  logType(type: EventType): void {
    const draft = this.draft(type.eventTypeId, type);
    if (!this.canLog(type)) return;
    const text = type.hasText ? draft.text.trim() : '';
    let label = text ? `${type.name} — ${text}` : type.name;
    if (type.hasQuantity) {
      label += ` × ${draft.quantity}${type.quantityLabel ? ' ' + type.quantityLabel : ''}`;
    }
    this.submit(type.eventTypeId, label, {
      eventTypeId: type.eventTypeId,
      quantity: type.hasQuantity ? draft.quantity! : undefined,
      text: text === '' ? undefined : text,
    });
  }

  canLogFreeText(): boolean {
    return !this.draft(FREE_TEXT_ROW).saving && this.freeText.trim().length > 0;
  }

  logFreeText(): void {
    if (!this.canLogFreeText()) return;
    this.submit(FREE_TEXT_ROW, this.freeText.trim(), { description: this.freeText.trim() });
  }

  private submit(rowId: string, label: string, event: NewEvent): void {
    const draft = this.draft(rowId);
    const notes = draft.notes.trim();
    const occurredAt = this.occurredAt();
    if (occurredAt === null) {
      this.showStatus('The date or time is not valid.', false);
      return;
    }
    draft.saving = true;
    this.eventService
      .log({ ...event, notes: notes === '' ? undefined : notes, occurredAt })
      .subscribe({
        next: () => {
          this.drafts.delete(rowId);
          if (rowId === FREE_TEXT_ROW) this.freeText = '';
          const when = this.timeEdited ? ` at ${this.time} on ${this.date}` : '';
          this.resetToNow();
          this.showStatus(`Logged: ${label}${when}`, true);
        },
        error: (error) => {
          draft.saving = false;
          this.showStatus(describeError(error, 'log that'), false);
        },
      });
  }

  /** The chosen time as an ISO string, undefined for "now", or null if the fields are invalid. */
  private occurredAt(): string | undefined | null {
    if (!this.timeEdited) return undefined;
    const when = new Date(`${this.date}T${this.time}`);
    return isNaN(when.getTime()) ? null : when.toISOString();
  }

  private showStatus(text: string, ok: boolean): void {
    this.status = { text, ok };
    clearTimeout(this.statusTimer);
    this.statusTimer = setTimeout(() => (this.status = null), ok ? 4000 : 8000);
  }
}

function pad(n: number): string {
  return n.toString().padStart(2, '0');
}

function isWholeNumberFromOne(value: number | null): boolean {
  return value !== null && Number.isInteger(value) && value >= 1;
}
