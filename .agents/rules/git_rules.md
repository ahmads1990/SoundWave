# Git & Commit Rules

- **No Commit Message Prefixes**: Do not use conventional commit prefixes or scopes such as `feat:`, `feat(...)`, `fix:`, `fix(...)`, `chore:`, `chore(...)`, `refactor:`, `docs:`, etc.
- **Direct & Descriptive Subject**: Write a short, clear, capitalized subject line stating what was accomplished directly (e.g., `Move Catalog tables to Catalog schema`), with no conventional prefixes (`feat:`, `fix:`, etc.).
- **Concise Body**: Add a concise bullet-point description (for multi-part changes) or a brief plain-text description (for single-focus changes), whichever is more appropriate.
- **History Preservation**: Keep existing past commit names intact; do not rewrite or rebase past commits.
- **Safety Protocol**: Always present proposed Git operations (branch, commit, push) and wait for user confirmation before executing. Report exact commit hashes and affected files post-execution.
