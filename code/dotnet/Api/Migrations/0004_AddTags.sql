-- Tags: short labels such as "Wet", "Dry" or "Difficult", stored as a JSON array of names.
-- An event type's Tags are the ones offered as chips on the Log page, in display order; they
-- are a convenience, not a constraint. An event's Tags are the names it was logged with, kept
-- as they were (renaming or removing a type's tag doesn't change past events).

ALTER TABLE EventTypes ADD COLUMN Tags TEXT NOT NULL DEFAULT '[]';

ALTER TABLE Events ADD COLUMN Tags TEXT NOT NULL DEFAULT '[]';
