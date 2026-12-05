import { ChangeDetectionStrategy, Component, OnInit, inject } from '@angular/core';
import { AsyncPipe, NgTemplateOutlet } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { Observable, forkJoin, map } from 'rxjs';
import { EventType, EventTypeChanges, EventTypeService, describeError } from '../../services/event-type.service';

/**
 * Edits the list of event types offered on the Log page: add, change, reorder and archive
 * them. Archived types are kept (past events refer to them) and can be restored.
 */
@Component({
  selector: 'app-event-types-page',
  imports: [AsyncPipe, FormsModule, NgTemplateOutlet],
  templateUrl: './event-types-page.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
})
export class EventTypesPageComponent implements OnInit {
  private readonly eventTypeService = inject(EventTypeService);

  readonly active$ = this.eventTypeService.activeEventTypes$;
  readonly archived$ = this.eventTypeService.eventTypes$.pipe(map((types) => types.filter((t) => t.archived)));
  readonly loadError$ = this.eventTypeService.error$;

  newType: EventTypeChanges = blankChanges();
  // The type being edited, and its fields as edited so far.
  editingId: string | null = null;
  editing: EventTypeChanges = blankChanges();
  showArchived = false;
  error: string | null = null;
  busy = false;

  ngOnInit(): void {
    this.eventTypeService.load();
  }

  readonly canSave = (changes: EventTypeChanges) => !this.busy && changes.name.trim() !== '' && validDefault(changes);

  add(): void {
    if (!this.canSave(this.newType)) return;
    this.run(this.eventTypeService.create(tidy(this.newType)), 'add that event type', () => {
      this.newType = blankChanges();
    });
  }

  startEdit(type: EventType): void {
    this.editingId = type.eventTypeId;
    this.editing = {
      name: type.name,
      hasQuantity: type.hasQuantity,
      quantityLabel: type.quantityLabel ?? '',
      defaultQuantity: type.defaultQuantity,
      hasText: type.hasText,
      textLabel: type.textLabel ?? '',
    };
    this.error = null;
  }

  cancelEdit(): void {
    this.editingId = null;
  }

  saveEdit(type: EventType): void {
    if (!this.canSave(this.editing)) return;
    this.run(this.eventTypeService.update({ ...type, ...tidy(this.editing) }), 'save that event type', () => {
      this.editingId = null;
    });
  }

  archive(type: EventType): void {
    this.run(this.eventTypeService.archive(type.eventTypeId), 'archive that event type');
  }

  restore(type: EventType, active: EventType[]): void {
    const sortOrder = active.length === 0 ? 0 : Math.max(...active.map((t) => t.sortOrder)) + 1;
    this.run(this.eventTypeService.update({ ...type, archived: false, sortOrder }), 'restore that event type');
  }

  /** Moves a type up (-1) or down (+1), renumbering the whole list so the order is unambiguous. */
  move(active: EventType[], index: number, step: -1 | 1): void {
    const target = index + step;
    if (target < 0 || target >= active.length || this.busy) return;
    const reordered = [...active];
    [reordered[index], reordered[target]] = [reordered[target], reordered[index]];
    const changed = reordered
      .map((type, position) => ({ ...type, sortOrder: position }))
      .filter((type) => type.sortOrder !== active.find((t) => t.eventTypeId === type.eventTypeId)!.sortOrder);
    this.run(forkJoin(changed.map((type) => this.eventTypeService.update(type))), 'reorder the event types');
  }

  private run(request: Observable<unknown>, action: string, onSuccess?: () => void): void {
    this.busy = true;
    this.error = null;
    request.subscribe({
      next: () => {
        this.busy = false;
        onSuccess?.();
      },
      error: (error) => {
        this.busy = false;
        this.error = describeError(error, action);
      },
    });
  }
}

function blankChanges(): EventTypeChanges {
  return { name: '', hasQuantity: false, quantityLabel: '', defaultQuantity: null, hasText: false, textLabel: '' };
}

/** Trims the fields; a type without a quantity has no label or default, and one without text no text label. */
function tidy(changes: EventTypeChanges): EventTypeChanges {
  const quantityLabel = changes.quantityLabel?.trim() ?? '';
  const textLabel = changes.textLabel?.trim() ?? '';
  return {
    name: changes.name.trim(),
    hasQuantity: changes.hasQuantity,
    quantityLabel: changes.hasQuantity && quantityLabel !== '' ? quantityLabel : null,
    defaultQuantity: changes.hasQuantity ? changes.defaultQuantity : null,
    hasText: changes.hasText,
    textLabel: changes.hasText && textLabel !== '' ? textLabel : null,
  };
}

/** A default quantity is optional, but if given must be a whole number of at least 1. */
export function validDefault(changes: EventTypeChanges): boolean {
  const value = changes.defaultQuantity;
  return !changes.hasQuantity || value === null || (Number.isInteger(value) && value >= 1);
}
