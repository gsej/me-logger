import { ChangeDetectionStrategy, Component, DestroyRef, ElementRef, OnInit, ViewChild, inject } from '@angular/core';
import { AsyncPipe, NgTemplateOutlet } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Observable, combineLatest, forkJoin, map } from 'rxjs';
import { EventType, EventTypeChanges, EventTypeService, describeError } from '../../services/event-type.service';

/**
 * The add and edit forms: an event type's fields, with each tag in an object so its input can
 * edit it, plus the tag being typed but not yet added.
 */
interface TypeForm extends Omit<EventTypeChanges, 'tags'> {
  tags: { name: string }[];
  newTag: string;
}

/**
 * Edits the list of event types offered on the Log page: add, change, reorder and archive
 * them, and edit each one's tags. Archived types are kept (past events refer to them) and can
 * be restored. A link with ?edit=<eventTypeId> (from the Log page) opens that type's edit form.
 */
@Component({
  selector: 'app-event-types-page',
  imports: [AsyncPipe, FormsModule, NgTemplateOutlet],
  templateUrl: './event-types-page.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
})
export class EventTypesPageComponent implements OnInit {
  private readonly eventTypeService = inject(EventTypeService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);

  @ViewChild('scroller') scroller?: ElementRef<HTMLElement>;

  readonly active$ = this.eventTypeService.activeEventTypes$;
  readonly archived$ = this.eventTypeService.eventTypes$.pipe(map((types) => types.filter((t) => t.archived)));
  readonly loadError$ = this.eventTypeService.error$;


  newType: TypeForm = blankForm();
  // The type being edited, and its fields as edited so far.
  editingId: string | null = null;
  editing: TypeForm = blankForm();
  showArchived = false;
  error: string | null = null;
  busy = false;

  ngOnInit(): void {
    this.eventTypeService.load();
    // Open the type named by ?edit= once it has loaded, then drop the parameter so it
    // doesn't reopen the form later.
    combineLatest([this.route.queryParamMap, this.active$])
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(([params, active]) => {
        const id = params.get('edit');
        const type = id ? active.find((t) => t.eventTypeId === id) : undefined;
        if (!type) return;
        this.startEdit(type);
        this.router.navigate([], {
          relativeTo: this.route,
          queryParams: { edit: null },
          queryParamsHandling: 'merge',
          replaceUrl: true,
        });
        setTimeout(() => this.scrollTo(type.eventTypeId));
      });
  }

  readonly canSave = (form: TypeForm) =>
    !this.busy && form.name.trim() !== '' && validDefault(form) && !hasRepeatedTag(form);

  readonly hasRepeatedTag = hasRepeatedTag;

  add(): void {
    if (!this.canSave(this.newType)) return;
    this.run(this.eventTypeService.create(tidy(this.newType)), 'add that event type', () => {
      this.newType = blankForm();
    });
  }

  /** Adds the typed tag to the form (it is saved with the type). */
  addTag(form: TypeForm): void {
    const name = form.newTag.trim();
    if (name === '' || form.tags.some((tag) => sameName(tag.name, name))) return;
    form.tags = [...form.tags, { name }];
    form.newTag = '';
  }

  removeTag(form: TypeForm, index: number): void {
    form.tags = form.tags.filter((_, i) => i !== index);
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
      tags: type.tags.map((name) => ({ name })),
      newTag: '',
    };
    this.error = null;
  }

  cancelEdit(): void {
    this.editingId = null;
  }

  saveEdit(type: EventType): void {
    if (!this.canSave(this.editing)) return;
    const { tags, ...fields } = tidy(this.editing);
    this.run(this.eventTypeService.update({ ...type, ...fields }, tags), 'save that event type', () => {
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

  /** Scrolls the page so the type's card is at the top. */
  private scrollTo(eventTypeId: string): void {
    const scroller = this.scroller?.nativeElement;
    const card = scroller?.querySelector(`[data-event-type-id="${eventTypeId}"]`);
    if (!scroller || !card) return;
    scroller.scrollTop += card.getBoundingClientRect().top - scroller.getBoundingClientRect().top;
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

function blankForm(): TypeForm {
  return {
    name: '',
    hasQuantity: false,
    quantityLabel: '',
    defaultQuantity: null,
    hasText: false,
    textLabel: '',
    tags: [],
    newTag: '',
  };
}

/**
 * Trims the fields; a type without a quantity has no label or default, and one without text no
 * text label. Tags emptied by editing are dropped, and a tag typed but not yet added is added.
 */
function tidy(changes: TypeForm): EventTypeChanges {
  const quantityLabel = changes.quantityLabel?.trim() ?? '';
  const textLabel = changes.textLabel?.trim() ?? '';
  return {
    name: changes.name.trim(),
    hasQuantity: changes.hasQuantity,
    quantityLabel: changes.hasQuantity && quantityLabel !== '' ? quantityLabel : null,
    defaultQuantity: changes.hasQuantity ? changes.defaultQuantity : null,
    hasText: changes.hasText,
    textLabel: changes.hasText && textLabel !== '' ? textLabel : null,
    tags: allTags(changes),
  };
}

/** The form's tags, trimmed, without blank ones, plus the one typed but not yet added. */
function allTags(form: TypeForm): string[] {
  const tags = form.tags.map((tag) => tag.name.trim()).filter((name) => name !== '');
  const pending = form.newTag.trim();
  return pending !== '' && !tags.some((name) => sameName(name, pending)) ? [...tags, pending] : tags;
}

/** Whether two of the form's tags have the same name (tag names are compared ignoring case). */
function hasRepeatedTag(form: TypeForm): boolean {
  const names = form.tags.map((tag) => tag.name.trim().toLowerCase()).filter((name) => name !== '');
  return new Set(names).size !== names.length;
}

function sameName(a: string, b: string): boolean {
  return a.trim().toLowerCase() === b.trim().toLowerCase();
}

/** A default quantity is optional, but if given must be a whole number of at least 1. */
export function validDefault(changes: Pick<EventTypeChanges, 'hasQuantity' | 'defaultQuantity'>): boolean {
  const value = changes.defaultQuantity;
  return !changes.hasQuantity || value === null || (Number.isInteger(value) && value >= 1);
}
