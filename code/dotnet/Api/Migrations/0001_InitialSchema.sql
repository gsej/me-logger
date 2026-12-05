-- The initial schema: users, each user's event types (the events offered on the Log page),
-- and the events they have logged.

CREATE TABLE Users (
    UserId TEXT NOT NULL PRIMARY KEY
);

-- A kind of event a user can log with one tap. HasQuantity adds a whole-number quantity
-- (labelled by QuantityLabel, e.g. "pills", and pre-filled with DefaultQuantity if set).
-- HasText adds an optional short text input (labelled by TextLabel), separate from the notes.
-- Removing a type archives it, so the events already logged against it keep their reference.
CREATE TABLE EventTypes (
    EventTypeId TEXT NOT NULL PRIMARY KEY,
    UserId TEXT NOT NULL,
    Name TEXT NOT NULL,
    HasQuantity INTEGER NOT NULL DEFAULT 0,
    QuantityLabel TEXT,
    DefaultQuantity INTEGER,
    HasText INTEGER NOT NULL DEFAULT 0,
    TextLabel TEXT,
    SortOrder INTEGER NOT NULL DEFAULT 0,
    Archived INTEGER NOT NULL DEFAULT 0
);

CREATE INDEX IX_EventTypes_UserId ON EventTypes (UserId);

-- Something that happened. EventTypeId is NULL for a free-text event. Description holds the
-- free text, or the type's name as it was when the event was logged. Text is the value of
-- the type's text input, if it has one.
CREATE TABLE Events (
    EventId TEXT NOT NULL PRIMARY KEY,
    UserId TEXT NOT NULL,
    OccurredAt TEXT NOT NULL,
    EventTypeId TEXT REFERENCES EventTypes (EventTypeId),
    Description TEXT NOT NULL,
    Quantity INTEGER,
    Text TEXT,
    Notes TEXT,
    Deleted INTEGER NOT NULL DEFAULT 0
);

CREATE INDEX IX_Events_UserId_OccurredAt ON Events (UserId, OccurredAt);
