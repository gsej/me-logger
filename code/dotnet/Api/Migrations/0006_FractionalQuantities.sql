-- Fractional quantities: Events.Quantity and EventTypes.DefaultQuantity hold positive numbers up
-- to 2 decimal places, stored as invariant-culture TEXT (as decimals are in the sibling apps).
-- SQLite can't change a column's type, so both tables are rebuilt, copying the existing whole
-- numbers into the TEXT columns.
--
-- Events has a foreign key to EventTypes, so EventTypes can't be dropped while Events references
-- it (and a script runs inside a transaction, where foreign_keys can't be turned off). Events is
-- therefore rebuilt in two passes: first without the foreign key, so EventTypes can be rebuilt,
-- then again with it.

CREATE TABLE Events_stage (
    EventId TEXT NOT NULL PRIMARY KEY,
    UserId TEXT NOT NULL,
    OccurredAt TEXT NOT NULL,
    EventTypeId TEXT,
    Description TEXT NOT NULL,
    Quantity TEXT,
    Text TEXT,
    Notes TEXT,
    Deleted INTEGER NOT NULL DEFAULT 0,
    Tags TEXT NOT NULL DEFAULT '[]'
);

INSERT INTO Events_stage (EventId, UserId, OccurredAt, EventTypeId, Description, Quantity, Text, Notes, Deleted, Tags)
SELECT EventId, UserId, OccurredAt, EventTypeId, Description, Quantity, Text, Notes, Deleted, Tags
FROM Events;

DROP TABLE Events;
ALTER TABLE Events_stage RENAME TO Events;

CREATE TABLE EventTypes_new (
    EventTypeId TEXT NOT NULL PRIMARY KEY,
    UserId TEXT NOT NULL,
    Name TEXT NOT NULL,
    HasQuantity INTEGER NOT NULL DEFAULT 0,
    QuantityLabel TEXT,
    DefaultQuantity TEXT,
    HasText INTEGER NOT NULL DEFAULT 0,
    TextLabel TEXT,
    SortOrder INTEGER NOT NULL DEFAULT 0,
    Archived INTEGER NOT NULL DEFAULT 0,
    Tags TEXT NOT NULL DEFAULT '[]'
);

INSERT INTO EventTypes_new (EventTypeId, UserId, Name, HasQuantity, QuantityLabel, DefaultQuantity, HasText, TextLabel, SortOrder, Archived, Tags)
SELECT EventTypeId, UserId, Name, HasQuantity, QuantityLabel, DefaultQuantity, HasText, TextLabel, SortOrder, Archived, Tags
FROM EventTypes;

DROP TABLE EventTypes;
ALTER TABLE EventTypes_new RENAME TO EventTypes;
CREATE INDEX IX_EventTypes_UserId ON EventTypes (UserId);

CREATE TABLE Events_new (
    EventId TEXT NOT NULL PRIMARY KEY,
    UserId TEXT NOT NULL,
    OccurredAt TEXT NOT NULL,
    EventTypeId TEXT REFERENCES EventTypes (EventTypeId),
    Description TEXT NOT NULL,
    Quantity TEXT,
    Text TEXT,
    Notes TEXT,
    Deleted INTEGER NOT NULL DEFAULT 0,
    Tags TEXT NOT NULL DEFAULT '[]'
);

INSERT INTO Events_new (EventId, UserId, OccurredAt, EventTypeId, Description, Quantity, Text, Notes, Deleted, Tags)
SELECT EventId, UserId, OccurredAt, EventTypeId, Description, Quantity, Text, Notes, Deleted, Tags
FROM Events;

DROP TABLE Events;
ALTER TABLE Events_new RENAME TO Events;
CREATE INDEX IX_Events_UserId_OccurredAt ON Events (UserId, OccurredAt);
