# Naming Rules

- **Explicit Role Suffix**: Every non-entity, non-DTO class must end with a clear role suffix stating what it is (`Service`, `Helper`, `Repository`, `Handler`, `Endpoint`, `Validator`, `Consumer`, `Job`, `Factory`, `Configurator`, `Extensions`, etc.).
- **No Vague Nouns**: Avoid vague standalone suffixes such as `Writer`, `Manager`, `Processor`, or `Utility`.
- **Describe Target & Location**: Include what the class acts on and where (e.g., storage, Redis, database, or in-memory playlist text) so a reader does not have to open the file to know what it touches.
