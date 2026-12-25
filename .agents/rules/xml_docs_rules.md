# XML Documentation Rules

- **Summaries Everywhere**: Every C# class, record, interface, enum, constructor, method, and property you add or change must have an XML `<summary>`, including `private` and `internal` members. Members that implement a documented interface or base member use `/// <inheritdoc />`.
- **Plain & Short**: One to three short lines in plain English: what it does, plus anything a caller would not expect (what `null` means, what gets retried, what is skipped).
- **No Restating the Name**: `Gets the track id` on `GetTrackId` adds nothing; say where it comes from or when it is missing.
- **Keep It True**: When behavior changes, update the summary in the same change.
- **Readable Splits**: Split long methods into meaningful steps, not tiny one-use helpers.
