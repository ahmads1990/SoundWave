# Region Rules

- **Group Members**: Group the members of C# classes you add or change into `#region` blocks, in this order:
  1. `Constants`
  2. `Fields`
  3. `Constructors` (only when the class has more than one constructor)
  4. `Public Methods`
  5. `Private Methods`
- **No Empty Regions**: Leave out any region that would have nothing in it.
